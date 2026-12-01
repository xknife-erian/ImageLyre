using System.Windows.Input;

namespace ImageLyre.Feature.Plugins.Internal;

/// <summary>插件面板的最小刷新命令：始终可执行，执行时触发治理刷新。</summary>
internal sealed class RefreshCommand : ICommand
{
    private readonly Action _execute;

    internal RefreshCommand(Action execute)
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
