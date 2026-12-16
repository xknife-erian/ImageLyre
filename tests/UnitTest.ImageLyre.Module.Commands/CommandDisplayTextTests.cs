using System.Globalization;
using FluentAssertions;
using ImageLyre.Contracts;
using ImageLyre.Contracts.Commands;
using Xunit;

namespace ImageLyre.Module.Commands.Tests;

/// <summary>守住 <see cref="CommandDisplayText"/> 的标题、分类、描述回退顺序与不返回裸资源键的契约。</summary>
public sealed class CommandDisplayTextTests
{
    #region 标题回退

    [Fact(DisplayName = "1.TitleKey 在当前语言命中时返回本地化标题，不采用 DisplayName")]
    public void Test001()
    {
        // Arrange
        var localization = new FakeLocalizationService(("lyre.test.title", "本地化标题"));
        CommandDescriptor descriptor = TestCommands.Create(displayName: "回退标题", titleKey: "lyre.test.title");

        // Act
        var found = CommandDisplayText.TryResolveTitle(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("本地化标题");
        localization.RequestedKeys.Should().ContainSingle().Which.Should().Be("lyre.test.title");
    }

    [Fact(DisplayName = "2.TitleKey 未命中时回退 DisplayName，不返回资源键")]
    public void Test002()
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(displayName: "回退标题", titleKey: "lyre.test.title");

        // Act
        var found = CommandDisplayText.TryResolveTitle(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("回退标题");
        localization.RequestedKeys.Should().ContainSingle().Which.Should().Be("lyre.test.title");
    }

    [Theory(DisplayName = "3.TitleKey 为空或空白时不查询本地化服务，直接回退 DisplayName")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Test003(string? titleKey)
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(displayName: "回退标题", titleKey: titleKey);

        // Act
        var found = CommandDisplayText.TryResolveTitle(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("回退标题");
        localization.RequestedKeys.Should().BeEmpty();
    }

    [Fact(DisplayName = "4.TitleKey 命中但返回空白文本时继续回退 DisplayName")]
    public void Test004()
    {
        // Arrange
        var localization = new FakeLocalizationService(("lyre.test.title", "   "));
        CommandDescriptor descriptor = TestCommands.Create(displayName: "回退标题", titleKey: "lyre.test.title");

        // Act
        var found = CommandDisplayText.TryResolveTitle(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("回退标题");
    }

    [Theory(DisplayName = "5.TitleKey 未命中且 DisplayName 为空或空白时返回 false 与空文本，不返回资源键")]
    [InlineData("")]
    [InlineData("   ")]
    public void Test005(string displayName)
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(displayName: displayName, titleKey: "lyre.test.title");

        // Act
        var found = CommandDisplayText.TryResolveTitle(localization, descriptor, out var text);

        // Assert
        found.Should().BeFalse();
        text.Should().BeEmpty();
    }

    #endregion

    #region 分类回退

    [Fact(DisplayName = "6.CategoryKey 在当前语言命中时返回本地化分类")]
    public void Test101()
    {
        // Arrange
        var localization = new FakeLocalizationService(("lyre.test.category", "本地化分类"));
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            categoryKey: "lyre.test.category",
            category: "回退分类");

        // Act
        var found = CommandDisplayText.TryResolveCategory(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("本地化分类");
    }

    [Fact(DisplayName = "7.CategoryKey 未命中时回退 Category，不返回资源键")]
    public void Test102()
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            categoryKey: "lyre.test.category",
            category: "回退分类");

        // Act
        var found = CommandDisplayText.TryResolveCategory(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("回退分类");
        localization.RequestedKeys.Should().ContainSingle().Which.Should().Be("lyre.test.category");
    }

    [Theory(DisplayName = "8.CategoryKey 与 Category 都为空或空白时返回 false 与空文本，不回退 DisplayName")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Test103(string? categoryKey)
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(
            displayName: "测试命令",
            titleKey: null,
            categoryKey: categoryKey,
            category: null);

        // Act
        var found = CommandDisplayText.TryResolveCategory(localization, descriptor, out var text);

        // Assert
        found.Should().BeFalse();
        text.Should().BeEmpty();
        localization.RequestedKeys.Should().BeEmpty();
    }

    [Fact(DisplayName = "9.CategoryKey 命中但返回空白文本时继续回退 Category")]
    public void Test104()
    {
        // Arrange
        var localization = new FakeLocalizationService(("lyre.test.category", "   "));
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            categoryKey: "lyre.test.category",
            category: "回退分类");

        // Act
        var found = CommandDisplayText.TryResolveCategory(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("回退分类");
    }

    [Fact(DisplayName = "10.CategoryKey 未命中且 Category 缺失时返回 false 与空文本，不返回资源键")]
    public void Test105()
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            categoryKey: "lyre.test.category",
            category: null);

        // Act
        var found = CommandDisplayText.TryResolveCategory(localization, descriptor, out var text);

        // Assert
        found.Should().BeFalse();
        text.Should().BeEmpty();
        localization.RequestedKeys.Should().ContainSingle().Which.Should().Be("lyre.test.category");
    }

    #endregion

    #region 描述回退

    [Fact(DisplayName = "11.DescriptionKey 在当前语言命中时返回本地化描述")]
    public void Test201()
    {
        // Arrange
        var localization = new FakeLocalizationService(("lyre.test.description", "本地化描述"));
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            descriptionKey: "lyre.test.description",
            description: "回退描述");

        // Act
        var found = CommandDisplayText.TryResolveDescription(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("本地化描述");
    }

    [Fact(DisplayName = "12.DescriptionKey 未命中时回退 Description，不返回资源键")]
    public void Test202()
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            descriptionKey: "lyre.test.description",
            description: "回退描述");

        // Act
        var found = CommandDisplayText.TryResolveDescription(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("回退描述");
        localization.RequestedKeys.Should().ContainSingle().Which.Should().Be("lyre.test.description");
    }

    [Theory(DisplayName = "13.DescriptionKey 与 Description 都为空或空白时返回 false 与空文本，不用 DisplayName 充当描述")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Test203(string? descriptionKey)
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(
            displayName: "测试命令",
            titleKey: null,
            descriptionKey: descriptionKey,
            description: null);

        // Act
        var found = CommandDisplayText.TryResolveDescription(localization, descriptor, out var text);

        // Assert
        found.Should().BeFalse();
        text.Should().BeEmpty();
        localization.RequestedKeys.Should().BeEmpty();
    }

    [Fact(DisplayName = "14.DescriptionKey 命中但返回空白文本时继续回退 Description")]
    public void Test204()
    {
        // Arrange
        var localization = new FakeLocalizationService(("lyre.test.description", "   "));
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            descriptionKey: "lyre.test.description",
            description: "回退描述");

        // Act
        var found = CommandDisplayText.TryResolveDescription(localization, descriptor, out var text);

        // Assert
        found.Should().BeTrue();
        text.Should().Be("回退描述");
    }

    [Fact(DisplayName = "15.DescriptionKey 未命中且 Description 缺失时返回 false 与空文本，不返回资源键")]
    public void Test205()
    {
        // Arrange
        var localization = new FakeLocalizationService();
        CommandDescriptor descriptor = TestCommands.Create(
            titleKey: null,
            descriptionKey: "lyre.test.description",
            description: null);

        // Act
        var found = CommandDisplayText.TryResolveDescription(localization, descriptor, out var text);

        // Assert
        found.Should().BeFalse();
        text.Should().BeEmpty();
        localization.RequestedKeys.Should().ContainSingle().Which.Should().Be("lyre.test.description");
    }

    #endregion

    #region 参数校验

    [Fact(DisplayName = "16.TryResolveTitle 的 localization 为 null 时抛 ArgumentNullException")]
    public void Test301()
    {
        // Arrange
        CommandDescriptor descriptor = TestCommands.Create();

        // Act
        var act = () => CommandDisplayText.TryResolveTitle(null!, descriptor, out _);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithMessage("*localization*")
            .WithParameterName("localization");
    }

    [Fact(DisplayName = "17.TryResolveTitle 的 descriptor 为 null 时抛 ArgumentNullException")]
    public void Test302()
    {
        // Arrange
        var localization = new FakeLocalizationService();

        // Act
        var act = () => CommandDisplayText.TryResolveTitle(localization, null!, out _);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithMessage("*descriptor*")
            .WithParameterName("descriptor");
    }

    [Fact(DisplayName = "18.TryResolveCategory 的 localization 为 null 时抛 ArgumentNullException")]
    public void Test303()
    {
        // Arrange
        CommandDescriptor descriptor = TestCommands.Create();

        // Act
        var act = () => CommandDisplayText.TryResolveCategory(null!, descriptor, out _);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithMessage("*localization*")
            .WithParameterName("localization");
    }

    [Fact(DisplayName = "19.TryResolveCategory 的 descriptor 为 null 时抛 ArgumentNullException")]
    public void Test304()
    {
        // Arrange
        var localization = new FakeLocalizationService();

        // Act
        var act = () => CommandDisplayText.TryResolveCategory(localization, null!, out _);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithMessage("*descriptor*")
            .WithParameterName("descriptor");
    }

    [Fact(DisplayName = "20.TryResolveDescription 的 localization 为 null 时抛 ArgumentNullException")]
    public void Test305()
    {
        // Arrange
        CommandDescriptor descriptor = TestCommands.Create();

        // Act
        var act = () => CommandDisplayText.TryResolveDescription(null!, descriptor, out _);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithMessage("*localization*")
            .WithParameterName("localization");
    }

    [Fact(DisplayName = "21.TryResolveDescription 的 descriptor 为 null 时抛 ArgumentNullException")]
    public void Test306()
    {
        // Arrange
        var localization = new FakeLocalizationService();

        // Act
        var act = () => CommandDisplayText.TryResolveDescription(localization, null!, out _);

        // Assert
        act.Should().Throw<ArgumentNullException>()
            .WithMessage("*descriptor*")
            .WithParameterName("descriptor");
    }

    #endregion

    private sealed class FakeLocalizationService : ILocalizationService
    {
        private readonly Dictionary<string, string> _entries;

        public FakeLocalizationService(params (string Key, string Text)[] entries)
            => _entries = entries.ToDictionary(entry => entry.Key, entry => entry.Text);

        public List<string> RequestedKeys { get; } = [];

        public CultureInfo Current => CultureInfo.GetCultureInfo("zh-CN");

        public event EventHandler? LanguageChanged
        {
            add { }
            remove { }
        }

        public bool TryGet(string key, out string value)
        {
            RequestedKeys.Add(key);

            if (_entries.TryGetValue(key, out var text))
            {
                value = text;
                return true;
            }

            value = string.Empty;
            return false;
        }

        public string Get(string key) => throw new NotSupportedException("CommandDisplayText 不应调用 Get。");

        public void AddSource(ILocalizationSource source) => throw new NotSupportedException();

        public Task SetLanguageAsync(string cultureName) => throw new NotSupportedException();
    }
}
