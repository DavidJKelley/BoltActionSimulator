using System.Windows;
using System.Windows.Input;

namespace MfflManager.Theming;

/// <summary>Hooks up the caption buttons (minimize, maximize, restore, close) drawn by the Helm window template.</summary>
public static class WindowCommands
{
    /// <summary>Binds the minimise, maximise, restore and close commands for every window.</summary>
    public static void Register()
    {
        void Bind(RoutedCommand cmd, Action<Window> act, Func<Window, bool>? can = null) =>
            CommandManager.RegisterClassCommandBinding(typeof(Window), new CommandBinding(cmd,
                (s, _) => act((Window)s),
                (s, e) => { e.CanExecute = can?.Invoke((Window)s) ?? true; e.Handled = true; }));

        Bind(SystemCommands.CloseWindowCommand, SystemCommands.CloseWindow);
        Bind(SystemCommands.MinimizeWindowCommand, SystemCommands.MinimizeWindow,
            w => w.ResizeMode != ResizeMode.NoResize);
        Bind(SystemCommands.MaximizeWindowCommand, SystemCommands.MaximizeWindow,
            w => w.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip);
        Bind(SystemCommands.RestoreWindowCommand, SystemCommands.RestoreWindow);
    }
}
