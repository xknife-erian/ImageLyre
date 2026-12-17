using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Threading;
using FluentAssertions;
using ImageLyre.Feature.CommandPalette.Internal;
using ImageLyre.UI.Headless.Tests;
using Xunit;

namespace UnitTest.ImageLyre.Feature.CommandPalette;

/// <summary>搜索框 IME 组合状态跟踪：包装 TextInputMethodClient、跟踪 preedit、重置与释放。</summary>
[Collection("HeadlessUi")]
public sealed class CommandPaletteImeTests : HeadlessUiTestBase
{
    [Fact(DisplayName = "1.未取得输入法客户端时组合状态未知")]
    public async Task Test001()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var window = new Window();
            var textBox = new TextBox();
            window.Content = textBox;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            using var tracker = new CommandPaletteImeTracker(textBox);

            // Act
            bool known = tracker.TryGetCompositionState(out bool composing);

            // Assert
            known.Should().BeFalse();
            composing.Should().BeFalse();
            window.Close();
        });
    }

    [Fact(DisplayName = "2.包装搜索框客户端后按 preedit 非空跟踪组合态，清空与重置都退出组合")]
    public async Task Test002()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var window = new Window();
            var textBox = new TextBox();
            window.Content = textBox;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            using var tracker = new CommandPaletteImeTracker(textBox);
            var inner = new FakeTextInputMethodClient();
            var args = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent,
                Client = inner,
            };

            // Act
            textBox.RaiseEvent(args);
            CommandPaletteTextInputMethodClient wrapped = args.Client.Should()
                .NotBeSameAs(inner)
                .And.BeOfType<CommandPaletteTextInputMethodClient>().Subject;
            bool knownBefore = tracker.TryGetCompositionState(out bool composingBefore);
            wrapped.SetPreeditText("ni");
            bool knownDuring = tracker.TryGetCompositionState(out bool composingDuring);
            wrapped.SetPreeditText(string.Empty);
            bool knownAfter = tracker.TryGetCompositionState(out bool composingAfter);

            // Assert
            knownBefore.Should().BeTrue();
            composingBefore.Should().BeFalse();
            knownDuring.Should().BeTrue();
            composingDuring.Should().BeTrue();
            knownAfter.Should().BeTrue();
            composingAfter.Should().BeFalse();
            window.Close();
        });
    }

    [Fact(DisplayName = "3.跟踪器释放后退订搜索框事件、状态回到未知且不再包装新客户端")]
    public async Task Test003()
    {
        await RunOnHeadlessUiAsync(() =>
        {
            // Arrange
            var window = new Window();
            var textBox = new TextBox();
            window.Content = textBox;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var tracker = new CommandPaletteImeTracker(textBox);
            var first = new FakeTextInputMethodClient();
            var firstArgs = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent,
                Client = first,
            };
            textBox.RaiseEvent(firstArgs);
            TextInputMethodClient firstWrapper = firstArgs.Client!;
            tracker.Dispose();
            var second = new FakeTextInputMethodClient();
            var secondArgs = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent,
                Client = second,
            };

            // Act
            textBox.RaiseEvent(secondArgs);
            bool known = tracker.TryGetCompositionState(out bool composing);

            // Assert
            known.Should().BeFalse();
            composing.Should().BeFalse();
            secondArgs.Client.Should().NotBeSameAs(firstWrapper);
            window.Close();
        });
    }

    [Fact(DisplayName = "4.包装客户端透传 preedit 并在真实客户端重置时退出组合态，释放后退订")]
    public void Test004()
    {
        // Arrange
        var inner = new FakeTextInputMethodClient();
        var wrapper = new CommandPaletteTextInputMethodClient(inner);
        bool resetRaised = false;
        wrapper.ResetRequested += (_, _) => resetRaised = true;

        // Act
        wrapper.SetPreeditText("ni");
        bool composingAfterPreedit = wrapper.IsComposing;
        wrapper.SetPreeditText(string.Empty);
        bool composingAfterClear = wrapper.IsComposing;
        wrapper.SetPreeditText("hao", 1);
        bool composingAfterOffsetPreedit = wrapper.IsComposing;
        inner.RaiseReset();
        bool composingAfterReset = wrapper.IsComposing;
        bool resetForwarded = resetRaised;
        wrapper.Dispose();
        resetRaised = false;
        inner.RaiseReset();

        // Assert
        composingAfterPreedit.Should().BeTrue();
        composingAfterClear.Should().BeFalse();
        composingAfterOffsetPreedit.Should().BeTrue();
        composingAfterReset.Should().BeFalse();
        resetForwarded.Should().BeTrue();
        resetRaised.Should().BeFalse("包装客户端释放后必须退订真实客户端事件");
        inner.PreeditCalls.Should().Equal("ni", string.Empty, "hao");
        wrapper.Inner.Should().BeSameAs(inner);
    }

    private sealed class FakeTextInputMethodClient : TextInputMethodClient
    {
        public List<string?> PreeditCalls { get; } = [];

        public override Visual TextViewVisual => null!;

        public override bool SupportsPreedit => true;

        public override bool SupportsSurroundingText => true;

        public override string SurroundingText => string.Empty;

        public override Rect CursorRectangle => default;

        public override TextSelection Selection { get; set; }

        public override void SetPreeditText(string? preeditText) => PreeditCalls.Add(preeditText);

        public override void SetPreeditText(string? preeditText, int? cursorOffset) => PreeditCalls.Add(preeditText);

        public override void ExecuteContextMenuAction(ContextMenuAction action)
        {
        }

        public void RaiseReset() => RequestReset();
    }
}
