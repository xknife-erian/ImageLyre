using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference.Internal;
using Xunit;
using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>守住首选项树的层级、分组排序、通用节点与严格同组过滤。</summary>
public sealed class PreferenceTreeBuilderTests
{
    private static List<string> Flatten(IEnumerable<PreferenceTreeNode> nodes)
    {
        var result = new List<string>();

        foreach (var node in nodes)
        {
            result.Add(node.IsGeneral ? "通用" : string.Join('/', node.GroupNames));
            result.AddRange(Flatten(node.Children));
        }

        return result;
    }

    [Fact(DisplayName = "1.空集合构造成空树")]
    public void Test001()
    {
        // Arrange & Act
        IReadOnlyList<PreferenceTreeNode> tree = PreferenceTreeBuilder.Build([]);

        // Assert
        tree.Should().BeEmpty();
    }

    [Fact(DisplayName = "2.a/b/c 三层分组形成嵌套节点，兄弟按键段序号排序且输入顺序不影响结果")]
    public void Test002()
    {
        // Arrange
        var preferences = new[]
        {
            TestPreferences.Create("deep", ["a", "b", "c"]),
            TestPreferences.Create("other", ["z"]),
            TestPreferences.Create("root", ["a"]),
            TestPreferences.Create("mid", ["a", "b"]),
        };

        // Act
        IReadOnlyList<PreferenceTreeNode> tree = PreferenceTreeBuilder.Build(preferences);
        IReadOnlyList<PreferenceTreeNode> reversed = PreferenceTreeBuilder.Build(preferences.Reverse());

        // Assert
        tree.Select(node => node.Name).Should().Equal("a", "z");
        tree[0].GroupNames.Should().Equal("a");
        tree[0].Children.Select(node => node.Name).Should().Equal("b");
        tree[0].Children[0].GroupNames.Should().Equal("a", "b");
        tree[0].Children[0].Children.Select(node => node.Name).Should().Equal("c");
        tree[0].Children[0].Children[0].GroupNames.Should().Equal("a", "b", "c");
        tree[0].Children[0].Children[0].Children.Should().BeEmpty();
        Flatten(tree).Should().Equal(Flatten(reversed));
    }

    [Fact(DisplayName = "3.无分组偏好归入「通用」根节点并排在最前，显示名可本地化")]
    public void Test003()
    {
        // Arrange
        var preferences = new[]
        {
            TestPreferences.Create("other", ["z"]),
            TestPreferences.Create("general", []),
            TestPreferences.Create("first", ["a"]),
        };

        // Act
        IReadOnlyList<PreferenceTreeNode> tree = PreferenceTreeBuilder.Build(preferences);
        IReadOnlyList<PreferenceTreeNode> custom = PreferenceTreeBuilder.Build(preferences, "General");

        // Assert
        tree.Select(node => node.Name).Should().Equal("通用", "a", "z");
        tree[0].IsGeneral.Should().BeTrue();
        tree[0].GroupNames.Should().BeEmpty();
        tree[0].Preferences.Should().ContainSingle()
            .Which.PreferenceKey.Key.Should().Be("general");
        custom[0].Name.Should().Be("General");
        custom[0].IsGeneral.Should().BeTrue();
    }

    [Fact(DisplayName = "4.节点只收分组路径严格相等的偏好，父节点不混入子分组的项")]
    public void Test004()
    {
        // Arrange
        var preferences = new[]
        {
            TestPreferences.Create("aRoot", ["a"]),
            TestPreferences.Create("abChild", ["a", "b"]),
            TestPreferences.Create("general", []),
        };

        // Act
        IReadOnlyList<PreferenceTreeNode> tree = PreferenceTreeBuilder.Build(preferences);

        // Assert
        PreferenceTreeNode a = tree.Single(node => node.Name == "a");
        a.Preferences.Select(preference => preference.PreferenceKey.Key).Should().Equal("aRoot");
        a.Children.Single().Preferences.Select(preference => preference.PreferenceKey.Key)
            .Should().Equal("abChild");
        tree.Single(node => node.IsGeneral).Preferences
            .Select(preference => preference.PreferenceKey.Key).Should().Equal("general");
    }

    [Fact(DisplayName = "5.同组偏好按 Order 升序，非 layout 选项板按 0 参与排序")]
    public void Test005()
    {
        // Arrange
        var groups = new[] { "g" };
        var preferences = new[]
        {
            TestPreferences.Create("late", groups,
                new BoolPreferencePaletteParams(new PreferenceKey("late", groups), "晚", Order: 20)),
            TestPreferences.Create("middle", groups,
                new NumericPreferencePaletteParams(new PreferenceKey("middle", groups), "中", 0, Order: 10)),
            TestPreferences.Create("plain", groups,
                new DefaultPreferencePaletteParams(new PreferenceKey("plain", groups), true, "平")),
        };

        // Act
        IReadOnlyList<PreferenceTreeNode> tree = PreferenceTreeBuilder.Build(preferences);
        IReadOnlyList<PreferenceEntry> sorted = PreferenceTreeBuilder.Sort(preferences);

        // Assert
        tree.Single().Preferences.Select(preference => preference.PreferenceKey.Key)
            .Should().Equal("plain", "middle", "late");
        sorted.Select(preference => preference.PreferenceKey.Key).Should().Equal("plain", "middle", "late");
    }

    [Fact(DisplayName = "6.同 Order 的偏好按键的展平文本排序，输入顺序不影响结果")]
    public void Test006()
    {
        // Arrange
        var groups = new[] { "g" };
        var bravo = TestPreferences.Create("bravo", groups,
            new BoolPreferencePaletteParams(new PreferenceKey("bravo", groups), "B"));
        var alpha = TestPreferences.Create("alpha", groups,
            new BoolPreferencePaletteParams(new PreferenceKey("alpha", groups), "A"));

        // Act
        var forward = PreferenceTreeBuilder.Build([bravo, alpha]).Single().Preferences
            .Select(preference => preference.PreferenceKey.Key).ToArray();
        var backward = PreferenceTreeBuilder.Build([alpha, bravo]).Single().Preferences
            .Select(preference => preference.PreferenceKey.Key).ToArray();

        // Assert
        forward.Should().Equal("alpha", "bravo");
        backward.Should().Equal("alpha", "bravo");
    }
}
