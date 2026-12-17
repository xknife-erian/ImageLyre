using FluentAssertions;
using ImageLyre.Contracts.Commands;
using ImageLyre.Feature.CommandPalette.Internal;
using Xunit;

namespace UnitTest.ImageLyre.Feature.CommandPalette;

/// <summary>命令面板纯搜索逻辑：模式分区、当前语言解析、Keywords 与字段匹配、可用性置灰与空态。</summary>
public sealed class CommandPaletteSearchTests
{
    private static CommandDescriptor CreateCommand(
        string commandId,
        string displayName,
        string? titleKey = null,
        string? categoryKey = null,
        string? descriptionKey = null,
        string? category = null,
        string? description = null,
        IReadOnlyList<string>? keywords = null) => new()
        {
            CommandId = commandId,
            DisplayName = displayName,
            TitleKey = titleKey,
            Category = category,
            CategoryKey = categoryKey,
            Description = description,
            DescriptionKey = descriptionKey,
            Keywords = keywords,
            ExecuteAsync = (_, _) => Task.FromResult(CommandResult.Success()),
        };

    private static CommandPaletteResult Build(
        IReadOnlyList<CommandDescriptor> commands,
        IReadOnlyList<string>? recent,
        string? query,
        CommandPaletteMode mode,
        TestLocalizationService? localization = null,
        IReadOnlyDictionary<string, string>? gestures = null,
        IReadOnlySet<string>? disabled = null) =>
        CommandPaletteSearch.Build(
            commands,
            recent ?? [],
            query,
            mode,
            localization ?? new TestLocalizationService(),
            gestures,
            disabled);

    private static string[] FlattenIds(CommandPaletteResult result) =>
        [.. result.Sections.SelectMany(section => section.Items).Select(item => item.CommandId)];

    [Fact(DisplayName = "1.普通模式空查询按最近倒序显示最近分区，命令分区按标题排序且缺失最近项不显示")]
    public void Test001()
    {
        // Arrange
        CommandDescriptor alpha = CreateCommand("lyre.test.alpha", "Alpha");
        CommandDescriptor beta = CreateCommand("lyre.test.beta", "Beta");
        CommandDescriptor gamma = CreateCommand("lyre.test.gamma", "Gamma");

        // Act
        CommandPaletteResult result = Build(
            [gamma, beta, alpha],
            ["lyre.test.gamma", "missing.command", "lyre.test.beta", "lyre.test.beta"],
            null,
            CommandPaletteMode.Palette);

        // Assert
        result.EmptyState.Should().Be(CommandPaletteEmptyState.None);
        result.Sections.Should().HaveCount(2);
        result.Sections[0].Kind.Should().Be(CommandPaletteSectionKind.Recent);
        result.Sections[0].Items.Select(item => item.CommandId)
            .Should().Equal("lyre.test.gamma", "lyre.test.beta");
        result.Sections[1].Kind.Should().Be(CommandPaletteSectionKind.Commands);
        result.Sections[1].Items.Select(item => item.CommandId)
            .Should().Equal("lyre.test.alpha", "lyre.test.beta", "lyre.test.gamma");
    }

    [Theory(DisplayName = "2.空查询与纯空白查询匹配全部命令")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Test002(string? query)
    {
        // Arrange
        CommandDescriptor alpha = CreateCommand("lyre.test.alpha", "Alpha");
        CommandDescriptor beta = CreateCommand("lyre.test.beta", "Beta");

        // Act
        CommandPaletteResult result = Build([alpha, beta], null, query, CommandPaletteMode.Palette);

        // Assert
        result.Sections.Should().ContainSingle().Which.Kind.Should().Be(CommandPaletteSectionKind.Commands);
        FlattenIds(result).Should().Equal("lyre.test.alpha", "lyre.test.beta");
    }

    [Fact(DisplayName = "3.中文查询命中当前语言标题、Keywords、分类、描述与 CommandId")]
    public void Test003()
    {
        // Arrange
        var localization = new TestLocalizationService();
        localization.SetText("test.title", "关于", "About");
        localization.SetText("test.category", "帮助", "Help");
        localization.SetText("test.description", "查看产品与版本信息", "View product and version information");
        CommandDescriptor command = CreateCommand(
            "lyre.help.about",
            "AboutFallback",
            titleKey: "test.title",
            categoryKey: "test.category",
            descriptionKey: "test.description",
            keywords: ["旧菜单名", "about old"]);

        // Act & Assert
        foreach (string query in new[] { "关于", "旧菜单名", "帮助", "查看产品", "lyre.help.about", "ABOUT OLD" })
        {
            CommandPaletteResult result = Build([command], null, query, CommandPaletteMode.Palette, localization);
            FlattenIds(result).Should().ContainSingle($"查询 {query} 应命中当前语言字段或 Keywords")
                .Which.Should().Be("lyre.help.about");
        }
    }

    [Fact(DisplayName = "4.语言切换后标题与搜索字段改用新语言，旧语言标题不再命中")]
    public void Test004()
    {
        // Arrange
        var localization = new TestLocalizationService();
        localization.SetText("test.title", "设置", "Settings");
        CommandDescriptor command = CreateCommand("lyre.test.settings", "SettingsFallback", titleKey: "test.title");
        localization.SwitchLanguage("en-US");

        // Act
        CommandPaletteResult english = Build([command], null, "Settings", CommandPaletteMode.Palette, localization);
        CommandPaletteResult chinese = Build([command], null, "设置", CommandPaletteMode.Palette, localization);

        // Assert
        EnglishTitle(english).Should().Be("Settings");
        FlattenIds(english).Should().Equal("lyre.test.settings");
        chinese.EmptyState.Should().Be(CommandPaletteEmptyState.NoResults);
        chinese.Sections.Should().BeEmpty();
    }

    [Fact(DisplayName = "5.查询去掉首尾空白、不区分大小写且多个词必须全部命中")]
    public void Test005()
    {
        // Arrange
        CommandDescriptor command = CreateCommand("lyre.test.save", "Save File");

        // Act
        CommandPaletteResult matched = Build([command], null, "  SAVE   file ", CommandPaletteMode.Palette);
        CommandPaletteResult unmatched = Build([command], null, "save missing", CommandPaletteMode.Palette);

        // Assert
        FlattenIds(matched).Should().Equal("lyre.test.save");
        unmatched.EmptyState.Should().Be(CommandPaletteEmptyState.NoResults);
        unmatched.Sections.Should().BeEmpty();
    }

    [Fact(DisplayName = "6.查询命中 DisplayName，即使当前语言标题不同")]
    public void Test006()
    {
        // Arrange
        var localization = new TestLocalizationService();
        localization.SetText("test.title", "首选项", "Preferences");
        CommandDescriptor command = CreateCommand(
            "lyre.tools.preferences",
            "PreferencesFallback",
            titleKey: "test.title");

        // Act
        CommandPaletteResult result = Build([command], null, "PreferencesFallback", CommandPaletteMode.Palette, localization);

        // Assert
        FlattenIds(result).Should().Equal("lyre.tools.preferences");
        result.Sections.Single().Items.Single().Title.Should().Be("首选项");
    }

    [Fact(DisplayName = "7.标题键缺翻译时回退 DisplayName，不返回裸键且仍可搜索")]
    public void Test007()
    {
        // Arrange
        var localization = new TestLocalizationService();
        CommandDescriptor command = CreateCommand("lyre.test.fallback", "Fallback Title", titleKey: "missing.title");

        // Act
        CommandPaletteResult result = Build([command], null, "fallback", CommandPaletteMode.Palette, localization);

        // Assert
        CommandPaletteItem item = result.Sections.Single().Items.Single();
        item.Title.Should().Be("Fallback Title");
        item.Title.Should().NotBe("missing.title");
    }

    [Fact(DisplayName = "8.不可用命令仍可见可搜索但 IsEnabled 为 false，可用命令不受影响")]
    public void Test008()
    {
        // Arrange
        CommandDescriptor alpha = CreateCommand("lyre.test.alpha", "Alpha");
        CommandDescriptor beta = CreateCommand("lyre.test.beta", "Beta");
        var disabled = new HashSet<string>(StringComparer.Ordinal) { "lyre.test.alpha" };

        // Act
        CommandPaletteResult result = Build(
            [alpha, beta],
            null,
            "alpha",
            CommandPaletteMode.Palette,
            disabled: disabled);
        CommandPaletteResult all = Build([alpha, beta], null, null, CommandPaletteMode.Palette, disabled: disabled);

        // Assert
        CommandPaletteItem disabledItem = result.Sections.Single().Items.Should().ContainSingle().Subject;
        disabledItem.CommandId.Should().Be("lyre.test.alpha");
        disabledItem.IsEnabled.Should().BeFalse();
        all.Sections.Single().Items.Single(item => item.CommandId == "lyre.test.alpha")
            .IsEnabled.Should().BeFalse();
        all.Sections.Single().Items.Single(item => item.CommandId == "lyre.test.beta")
            .IsEnabled.Should().BeTrue();
    }

    [Fact(DisplayName = "9.手势映射按 CommandId 填入，缺失手势保持 null")]
    public void Test009()
    {
        // Arrange
        CommandDescriptor alpha = CreateCommand("lyre.test.alpha", "Alpha");
        CommandDescriptor beta = CreateCommand("lyre.test.beta", "Beta");
        var gestures = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["lyre.test.alpha"] = "Ctrl+A",
        };

        // Act
        CommandPaletteResult result = Build(
            [alpha, beta],
            null,
            null,
            CommandPaletteMode.Palette,
            gestures: gestures);

        // Assert
        result.Sections.Single().Items[0].Gesture.Should().Be("Ctrl+A");
        result.Sections.Single().Items[1].Gesture.Should().BeNull();
    }

    [Fact(DisplayName = "10.最近模式只显示最近分区，查询只过滤最近项")]
    public void Test010()
    {
        // Arrange
        CommandDescriptor alpha = CreateCommand("lyre.test.alpha", "Alpha");
        CommandDescriptor beta = CreateCommand("lyre.test.beta", "Beta");

        // Act
        CommandPaletteResult all = Build(
            [alpha, beta],
            ["lyre.test.beta", "lyre.test.alpha"],
            null,
            CommandPaletteMode.Recent);
        CommandPaletteResult filtered = Build(
            [alpha, beta],
            ["lyre.test.beta", "lyre.test.alpha"],
            "alpha",
            CommandPaletteMode.Recent);

        // Assert
        all.Sections.Should().ContainSingle().Which.Kind.Should().Be(CommandPaletteSectionKind.Recent);
        all.Sections.Single().Items.Select(item => item.CommandId)
            .Should().Equal("lyre.test.beta", "lyre.test.alpha");
        filtered.Sections.Should().ContainSingle().Which.Items.Select(item => item.CommandId)
            .Should().Equal("lyre.test.alpha");
    }

    [Fact(DisplayName = "11.最近模式无最近时为 NoRecent，查询无命中时为 NoResults")]
    public void Test011()
    {
        // Arrange
        CommandDescriptor alpha = CreateCommand("lyre.test.alpha", "Alpha");

        // Act
        CommandPaletteResult noRecent = Build([alpha], null, null, CommandPaletteMode.Recent);
        CommandPaletteResult noMatch = Build([alpha], ["lyre.test.alpha"], "missing", CommandPaletteMode.Recent);
        CommandPaletteResult missingRecent = Build([alpha], ["lyre.test.removed"], null, CommandPaletteMode.Recent);

        // Assert
        noRecent.EmptyState.Should().Be(CommandPaletteEmptyState.NoRecent);
        noRecent.Sections.Should().BeEmpty();
        noMatch.EmptyState.Should().Be(CommandPaletteEmptyState.NoResults);
        noMatch.Sections.Should().BeEmpty();
        missingRecent.EmptyState.Should().Be(CommandPaletteEmptyState.NoRecent);
        missingRecent.Sections.Should().BeEmpty();
    }

    [Fact(DisplayName = "12.普通模式非空查询同时过滤两区并隐藏空区，全部落空时为 NoResults")]
    public void Test012()
    {
        // Arrange
        CommandDescriptor alpha = CreateCommand("lyre.test.alpha", "Alpha");
        CommandDescriptor beta = CreateCommand("lyre.test.beta", "Beta");

        // Act
        CommandPaletteResult recentOnly = Build(
            [alpha, beta],
            ["lyre.test.beta"],
            "beta",
            CommandPaletteMode.Palette);
        CommandPaletteResult none = Build(
            [alpha, beta],
            ["lyre.test.beta"],
            "missing",
            CommandPaletteMode.Palette);

        // Assert
        recentOnly.Sections.Select(section => section.Kind)
            .Should().Equal(CommandPaletteSectionKind.Recent, CommandPaletteSectionKind.Commands);
        recentOnly.Sections[0].Items.Single().CommandId.Should().Be("lyre.test.beta");
        recentOnly.Sections[1].Items.Single().CommandId.Should().Be("lyre.test.beta");
        none.EmptyState.Should().Be(CommandPaletteEmptyState.NoResults);
        none.Sections.Should().BeEmpty();
    }

    [Fact(DisplayName = "13.命令分区同标题时按 CommandId 稳定排序")]
    public void Test013()
    {
        // Arrange
        CommandDescriptor second = CreateCommand("lyre.test.b", "Same");
        CommandDescriptor first = CreateCommand("lyre.test.a", "Same");

        // Act
        CommandPaletteResult result = Build([second, first], null, null, CommandPaletteMode.Palette);

        // Assert
        result.Sections.Single().Items.Select(item => item.CommandId)
            .Should().Equal("lyre.test.a", "lyre.test.b");
    }

    [Theory(DisplayName = "14.真实命令旧菜单名与中英文关键词可搜到对应命令")]
    [InlineData("帮助", "lyre.help.about")]
    [InlineData("关于", "lyre.help.about")]
    [InlineData("help", "lyre.help.about")]
    [InlineData("about", "lyre.help.about")]
    [InlineData("工具", "lyre.tools.preferences")]
    [InlineData("首选项", "lyre.tools.preferences")]
    [InlineData("设置", "lyre.tools.preferences")]
    [InlineData("tools", "lyre.tools.preferences")]
    [InlineData("preferences", "lyre.tools.preferences")]
    [InlineData("settings", "lyre.tools.preferences")]
    [InlineData("插件", "lyre.plugins.refresh")]
    [InlineData("刷新", "lyre.plugins.refresh")]
    [InlineData("治理", "lyre.plugins.refresh")]
    [InlineData("plugins", "lyre.plugins.refresh")]
    [InlineData("refresh", "lyre.plugins.refresh")]
    [InlineData("governance", "lyre.plugins.refresh")]
    [InlineData("浅色", "lyre.theme.light")]
    [InlineData("light", "lyre.theme.light")]
    [InlineData("深色", "lyre.theme.dark")]
    [InlineData("dark", "lyre.theme.dark")]
    [InlineData("跟随系统", "lyre.theme.system")]
    [InlineData("system", "lyre.theme.system")]
    public void Test014(string query, string expectedCommandId)
    {
        // Arrange
        TestLocalizationService localization = CreateLocalization();
        IReadOnlyList<CommandDescriptor> commands = CreateRealCommandCatalog();

        // Act
        CommandPaletteResult result = Build(commands, null, query, CommandPaletteMode.Palette, localization);

        // Assert
        FlattenIds(result).Should().Equal(expectedCommandId);
    }

    [Theory(DisplayName = "15.视图、主题与 view/theme 关键词命中三个主题命令")]
    [InlineData("视图")]
    [InlineData("主题")]
    [InlineData("view")]
    [InlineData("theme")]
    public void Test015(string query)
    {
        // Arrange
        TestLocalizationService localization = CreateLocalization();
        IReadOnlyList<CommandDescriptor> commands = CreateRealCommandCatalog();

        // Act
        CommandPaletteResult result = Build(commands, null, query, CommandPaletteMode.Palette, localization);

        // Assert
        FlattenIds(result).Should().BeEquivalentTo(
            "lyre.theme.light",
            "lyre.theme.dark",
            "lyre.theme.system");
    }

    private static TestLocalizationService CreateLocalization()
    {
        var localization = new TestLocalizationService();
        localization.SetText("test.about.title", "关于", "About");
        localization.SetText("test.preferences.title", "首选项", "Preferences");
        localization.SetText("test.plugins.title", "刷新治理面板", "Refresh governance panel");
        localization.SetText("test.theme.light.title", "浅色", "Light");
        localization.SetText("test.theme.dark.title", "深色", "Dark");
        localization.SetText("test.theme.system.title", "跟随系统", "Follow system");
        return localization;
    }

    private static IReadOnlyList<CommandDescriptor> CreateRealCommandCatalog() =>
    [
        CreateCommand(
            "lyre.help.about",
            "About",
            titleKey: "test.about.title",
            keywords: ["帮助", "关于", "help", "about"]),
        CreateCommand(
            "lyre.tools.preferences",
            "Preferences",
            titleKey: "test.preferences.title",
            keywords: ["工具", "首选项", "设置", "tools", "preferences", "settings"]),
        CreateCommand(
            "lyre.plugins.refresh",
            "Refresh governance panel",
            titleKey: "test.plugins.title",
            keywords: ["插件", "刷新", "治理", "plugins", "refresh", "governance"]),
        CreateCommand(
            "lyre.theme.light",
            "Light",
            titleKey: "test.theme.light.title",
            keywords: ["视图", "主题", "浅色", "view", "theme", "light"]),
        CreateCommand(
            "lyre.theme.dark",
            "Dark",
            titleKey: "test.theme.dark.title",
            keywords: ["视图", "主题", "深色", "view", "theme", "dark"]),
        CreateCommand(
            "lyre.theme.system",
            "Follow system",
            titleKey: "test.theme.system.title",
            keywords: ["视图", "主题", "跟随系统", "view", "theme", "system"]),
    ];

    private static string EnglishTitle(CommandPaletteResult result) =>
        result.Sections.Single().Items.Single().Title;
}
