using FluentAssertions;
using ImageLyre.Contracts.Preferences;
using ImageLyre.Feature.Preference.Internal;
using Xunit;
using PreferenceEntry = ImageLyre.Contracts.Preferences.Preference;

namespace UnitTest.ImageLyre.Feature.Preference;

/// <summary>守住保存会话的实例共享、调用契约、失败保留编辑值与重复保存口径。</summary>
public sealed class PreferenceEditSessionTests
{
    private static PreferenceEntry CreateBool(string key, bool value)
    {
        var preferenceKey = new PreferenceKey(key, "Test");

        return new PreferenceEntry(preferenceKey,
                                   value,
                                   new PreferenceSourceParams(),
                                   new BoolPreferencePaletteParams(preferenceKey, "布尔"))
        {
            CurrentValue = value,
        };
    }

    private static PreferenceTreeNode Node(params PreferenceEntry[] preferences) =>
        new("Test", ["Test"], [], preferences);

    [Fact(DisplayName = "1.选中节点后会话持有同一批偏好实例，改 CurrentValue 在节点与会话同时可见")]
    public void Test001()
    {
        // Arrange
        var preference = CreateBool("sample", false);
        var session = new PreferenceEditSession(
            new Lazy<IPreferencesService>(() => new FakePreferencesService()));

        // Act
        session.SelectNode(Node(preference));
        preference.CurrentValue = true;

        // Assert
        session.Page.Should().ContainSingle().Which.Should().BeSameAs(preference);
        session.Page[0].CurrentValue.Should().Be(true);
    }

    [Fact(DisplayName = "2.保存调用 MultiModifyPreference 一次并传入当前页全部偏好，成功返回 Saved")]
    public void Test002()
    {
        // Arrange
        var first = CreateBool("first", false);
        var second = CreateBool("second", true);
        var service = new FakePreferencesService();
        var session = new PreferenceEditSession(new Lazy<IPreferencesService>(() => service));
        session.SelectNode(Node(first, second));

        // Act
        PreferenceSaveOutcome outcome = session.Save();

        // Assert
        outcome.Should().Be(PreferenceSaveOutcome.Saved);
        service.SaveCalls.Should().ContainSingle();
        service.SaveCalls[0].Should().Equal(first, second);
        service.SaveCalls[0][0].Should().BeSameAs(first);
        session.LastError.Should().BeNull();
    }

    [Fact(DisplayName = "3.服务抛异常时返回 Failed，记录该异常且编辑值保留")]
    public void Test003()
    {
        // Arrange
        var preference = CreateBool("sample", false);
        var expected = new InvalidOperationException("保存失败");
        var service = new FakePreferencesService { SaveException = expected };
        var session = new PreferenceEditSession(new Lazy<IPreferencesService>(() => service));
        session.SelectNode(Node(preference));
        preference.CurrentValue = true;

        // Act
        PreferenceSaveOutcome outcome = session.Save();

        // Assert
        outcome.Should().Be(PreferenceSaveOutcome.Failed);
        session.LastError.Should().BeSameAs(expected);
        preference.CurrentValue.Should().Be(true);
    }

    [Fact(DisplayName = "4.服务返回 false 时返回 Failed，无异常可记且编辑值保留")]
    public void Test004()
    {
        // Arrange
        var preference = CreateBool("sample", false);
        var service = new FakePreferencesService { SaveResult = false };
        var session = new PreferenceEditSession(new Lazy<IPreferencesService>(() => service));
        session.SelectNode(Node(preference));
        preference.CurrentValue = true;

        // Act
        PreferenceSaveOutcome outcome = session.Save();

        // Assert
        outcome.Should().Be(PreferenceSaveOutcome.Failed);
        session.LastError.Should().BeNull();
        preference.CurrentValue.Should().Be(true);
    }

    [Fact(DisplayName = "5.同一页连续保存两次都交给服务，同值短路由服务负责且值不变")]
    public void Test005()
    {
        // Arrange
        var preference = CreateBool("sample", false);
        var service = new FakePreferencesService();
        var session = new PreferenceEditSession(new Lazy<IPreferencesService>(() => service));
        session.SelectNode(Node(preference));
        preference.CurrentValue = true;

        // Act
        PreferenceSaveOutcome first = session.Save();
        PreferenceSaveOutcome second = session.Save();

        // Assert
        first.Should().Be(PreferenceSaveOutcome.Saved);
        second.Should().Be(PreferenceSaveOutcome.Saved);
        service.SaveCalls.Should().HaveCount(2);
        service.SaveCalls[1].Should().Equal(preference);
        preference.CurrentValue.Should().Be(true);
    }

    [Fact(DisplayName = "6.切换节点后保存只提交新节点的偏好，Page 随之替换")]
    public void Test006()
    {
        // Arrange
        var first = CreateBool("first", false);
        var second = CreateBool("second", false);
        var service = new FakePreferencesService();
        var session = new PreferenceEditSession(new Lazy<IPreferencesService>(() => service));

        // Act
        session.SelectNode(Node(first));
        session.SelectNode(Node(second));
        PreferenceSaveOutcome outcome = session.Save();

        // Assert
        outcome.Should().Be(PreferenceSaveOutcome.Saved);
        service.SaveCalls[0].Should().Equal(second);
        session.Page.Should().ContainSingle().Which.Should().BeSameAs(second);
    }

    [Fact(DisplayName = "7.上次失败后再成功会清掉 LastError")]
    public void Test007()
    {
        // Arrange
        var preference = CreateBool("sample", false);
        var service = new FakePreferencesService { SaveException = new InvalidOperationException("第一次失败") };
        var session = new PreferenceEditSession(new Lazy<IPreferencesService>(() => service));
        session.SelectNode(Node(preference));
        session.Save().Should().Be(PreferenceSaveOutcome.Failed);

        // Act
        service.SaveException = null;
        PreferenceSaveOutcome outcome = session.Save();

        // Assert
        outcome.Should().Be(PreferenceSaveOutcome.Saved);
        session.LastError.Should().BeNull();
    }

    [Fact(DisplayName = "8.未选节点时保存空页也调用服务一次且不抛")]
    public void Test008()
    {
        // Arrange
        var service = new FakePreferencesService();
        var session = new PreferenceEditSession(new Lazy<IPreferencesService>(() => service));

        // Act
        PreferenceSaveOutcome outcome = session.Save();

        // Assert
        outcome.Should().Be(PreferenceSaveOutcome.Saved);
        session.Page.Should().BeEmpty();
        service.SaveCalls.Should().ContainSingle().Which.Should().BeEmpty();
    }
}
