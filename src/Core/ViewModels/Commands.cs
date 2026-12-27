using System.Windows.Input;

namespace ProjectLadder.Core.ViewModels;

/// <summary>泛型命令实现，便于携带参数。</summary>
public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _action;
    public RelayCommand(Action<T?> action) => _action = action;

    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter)
    {
        if (parameter is T typed)
        {
            _action(typed);
        }
        else if (parameter is null)
        {
            _action(default);
        }
    }
}
