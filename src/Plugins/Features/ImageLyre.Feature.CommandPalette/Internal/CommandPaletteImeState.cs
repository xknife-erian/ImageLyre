using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;

namespace ImageLyre.Feature.CommandPalette.Internal;

/// <summary>命令面板使用的 IME 组合状态接缝：查询当前是否处于 preedit 组合态。</summary>
internal interface ICommandPaletteImeState
{
    /// <summary>尝试取得组合状态。</summary>
    /// <param name="isComposing">取得状态时为是否处于组合态；无法取得时为 <see langword="false"/>。</param>
    /// <returns>能够判定组合状态时为 <see langword="true"/>；无法取得客户端或跟踪失效时为 <see langword="false"/>。</returns>
    bool TryGetCompositionState(out bool isComposing);
}

/// <summary>包装搜索框 <see cref="TextInputMethodClient"/> 的组合状态跟踪器；无法取得客户端时报告未知。</summary>
/// <remarks>
/// 包装器拦截 <see cref="TextInputMethodClient.SetPreeditText(string, int?)"/> 并跟踪非空 preedit，同时把其余成员与事件
/// 透传给真实客户端；跟踪器自身不改变 IME 行为。窗口关闭时调用 <see cref="Dispose"/> 退订事件并释放包装器。</remarks>
internal sealed class CommandPaletteImeTracker : ICommandPaletteImeState, IDisposable
{
    private readonly TextBox _textBox;
    private readonly Lock _gate = new();
    private CommandPaletteTextInputMethodClient? _client;
    private bool _disposed;

    /// <summary>为搜索框创建组合状态跟踪器。</summary>
    /// <param name="textBox">要跟踪的搜索框。</param>
    public CommandPaletteImeTracker(TextBox textBox)
    {
        ArgumentNullException.ThrowIfNull(textBox);
        _textBox = textBox;
        _textBox.AddHandler(
            InputElement.TextInputMethodClientRequestedEvent,
            OnClientRequested,
            RoutingStrategies.Bubble);
    }

    /// <inheritdoc />
    public bool TryGetCompositionState(out bool isComposing)
    {
        lock (_gate)
        {
            if (_disposed || _client is null)
            {
                isComposing = false;
                return false;
            }

            isComposing = _client.IsComposing;
            return true;
        }
    }

    /// <summary>退订搜索框事件、释放包装器并丢弃跟踪状态；重复调用幂等。</summary>
    public void Dispose()
    {
        CommandPaletteTextInputMethodClient? client;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            client = _client;
            _client = null;
        }

        _textBox.RemoveHandler(InputElement.TextInputMethodClientRequestedEvent, OnClientRequested);
        client?.Dispose();
    }

    private void OnClientRequested(object? sender, TextInputMethodClientRequestedEventArgs e)
    {
        if (e.Client is null)
            return;

        CommandPaletteTextInputMethodClient client;
        CommandPaletteTextInputMethodClient? previous;
        lock (_gate)
        {
            if (_disposed)
                return;

            if (_client is { } existing && ReferenceEquals(existing.Inner, e.Client))
            {
                e.Client = existing;
                return;
            }

            previous = _client;
            client = new CommandPaletteTextInputMethodClient(e.Client);
            _client = client;
        }

        previous?.Dispose();
        e.Client = client;
    }
}

/// <summary>命令面板的文本输入法客户端包装：透传真实客户端并跟踪 preedit 组合态。</summary>
/// <remarks>
/// 包装器在 <see cref="SetPreeditText(string?)"/> 与 <see cref="SetPreeditText(string?, int?)"/> 上按 preedit 是否为空更新
/// <see cref="IsComposing"/>，在真实客户端发出 <see cref="TextInputMethodClient.ResetRequested"/> 时清除组合态并转发请求；
/// 其余属性、方法与事件全部透传。释放时退订真实客户端事件，重复释放幂等。</remarks>
internal sealed class CommandPaletteTextInputMethodClient : TextInputMethodClient
{
    private readonly TextInputMethodClient _inner;
    private int _composing;
    private bool _disposed;

    /// <summary>包装一个真实输入法客户端。</summary>
    /// <param name="inner">被包装的客户端，不可为 <see langword="null"/>。</param>
    public CommandPaletteTextInputMethodClient(TextInputMethodClient inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _inner.TextViewVisualChanged += OnTextViewVisualChanged;
        _inner.CursorRectangleChanged += OnCursorRectangleChanged;
        _inner.SurroundingTextChanged += OnSurroundingTextChanged;
        _inner.SelectionChanged += OnSelectionChanged;
        _inner.ResetRequested += OnResetRequested;
        _inner.InputPaneActivationRequested += OnInputPaneActivationRequested;
    }

    /// <summary>被包装的真实客户端。</summary>
    public TextInputMethodClient Inner => _inner;

    /// <summary>当前是否处于非空 preedit 的组合态。</summary>
    public bool IsComposing => Volatile.Read(ref _composing) == 1;

    /// <inheritdoc />
    public override Visual TextViewVisual => _inner.TextViewVisual;

    /// <inheritdoc />
    public override bool SupportsPreedit => _inner.SupportsPreedit;

    /// <inheritdoc />
    public override bool SupportsSurroundingText => _inner.SupportsSurroundingText;

    /// <inheritdoc />
    public override string SurroundingText => _inner.SurroundingText;

    /// <inheritdoc />
    public override Rect CursorRectangle => _inner.CursorRectangle;

    /// <inheritdoc />
    public override TextSelection Selection
    {
        get => _inner.Selection;
        set => _inner.Selection = value;
    }

    /// <inheritdoc />
    public override void SetPreeditText(string? preeditText)
    {
        SetComposing(preeditText);
        _inner.SetPreeditText(preeditText);
    }

    /// <inheritdoc />
    public override void SetPreeditText(string? preeditText, int? cursorOffset)
    {
        SetComposing(preeditText);
        _inner.SetPreeditText(preeditText, cursorOffset);
    }

    /// <inheritdoc />
    public override void ExecuteContextMenuAction(ContextMenuAction action) =>
        _inner.ExecuteContextMenuAction(action);

    /// <summary>退订真实客户端事件；重复释放幂等。</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _inner.TextViewVisualChanged -= OnTextViewVisualChanged;
        _inner.CursorRectangleChanged -= OnCursorRectangleChanged;
        _inner.SurroundingTextChanged -= OnSurroundingTextChanged;
        _inner.SelectionChanged -= OnSelectionChanged;
        _inner.ResetRequested -= OnResetRequested;
        _inner.InputPaneActivationRequested -= OnInputPaneActivationRequested;
    }

    private void SetComposing(string? preeditText) =>
        Volatile.Write(ref _composing, string.IsNullOrEmpty(preeditText) ? 0 : 1);

    private void OnTextViewVisualChanged(object? sender, EventArgs e) => RaiseTextViewVisualChanged();

    private void OnCursorRectangleChanged(object? sender, EventArgs e) => RaiseCursorRectangleChanged();

    private void OnSurroundingTextChanged(object? sender, EventArgs e) => RaiseSurroundingTextChanged();

    private void OnSelectionChanged(object? sender, EventArgs e) => RaiseSelectionChanged();

    private void OnResetRequested(object? sender, EventArgs e)
    {
        Volatile.Write(ref _composing, 0);
        RequestReset();
    }

    private void OnInputPaneActivationRequested(object? sender, EventArgs e) =>
        RaiseInputPaneActivationRequested();
}
