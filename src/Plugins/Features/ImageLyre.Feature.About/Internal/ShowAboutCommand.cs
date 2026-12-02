using System.Windows.Input;

namespace ImageLyre.Feature.About.Internal;

/// <summary>工具条「关于」按钮的命令：始终可执行，执行时打开关于窗口。</summary>
internal sealed class ShowAboutCommand : ICommand
{
    private readonly Action _execute;

    internal ShowAboutCommand(Action execute)
    {
        ArgumentNullException.ThrowIfNull(execute);
        _execute = execute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => _execute();
}
