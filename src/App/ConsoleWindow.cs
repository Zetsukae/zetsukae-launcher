using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Zetsukae.Launcher;

// Opened from the tray menu. One at a time; the commands themselves are in Commands.
public sealed class ConsoleWindow : Window
{
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, DejaVu Sans Mono, monospace");
    private readonly Commands _commands;
    private readonly StackPanel _lines = new() { Spacing = 1 };
    private readonly ScrollViewer _scroll;
    private readonly TextBox _input;
    private readonly List<string> _history = new();
    private int _back;

    public ConsoleWindow(Commands commands)
    {
        _commands = commands;
        Title = "Zetsukae Launcher console";
        Width = 760;
        Height = 440;
        MinWidth = 480;
        MinHeight = 260;
        Background = Look.Brush(Look.Black);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new WindowIcon(Look.Picture("icon.png"));

        _scroll = new ScrollViewer { Content = _lines, Padding = new Thickness(16, 14, 16, 8) };
        _input = new TextBox
        {
            FontFamily = Mono,
            FontSize = 13,
            Foreground = Look.Brush(Look.White),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Watermark = "Type help",
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        _input.KeyDown += Typed;

        var prompt = new DockPanel { Margin = new Thickness(16, 8, 16, 12) };
        prompt.Children.Add(_input);

        var bar = new Border { BorderBrush = Look.Brush(Look.Edge), BorderThickness = new Thickness(0, 1, 0, 0), Background = Look.Brush(Look.Coal), Child = prompt };
        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(_scroll);
        Content = root;

        Write("Zetsukae Launcher console. Type help for the commands.", Look.Faded);
        Opened += (_, _) => _input.Focus();
    }

    // For the tests: runs a line as if typed.
    public void Enter(string typed)
    {
        Write(typed, Look.Faded);
        if (typed.Trim().Length > 0 && (_history.Count == 0 || _history[^1] != typed))
            _history.Add(typed);
        _back = _history.Count;
        List<string>? answer = _commands.Run(typed);
        if (answer is null)
            _lines.Children.Clear();
        else
            foreach (string line in answer)
                Write(line, line.StartsWith("'") || line.StartsWith("No ") ? Look.Warning : Look.White);
        Dispatcher.UIThread.Post(() => _scroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    public IEnumerable<string> Shown => _lines.Children.OfType<SelectableTextBlock>().Select(line => line.Text ?? "");

    private void Typed(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                string typed = _input.Text ?? "";
                _input.Text = "";
                Enter(typed);
                break;
            case Key.Up when _back > 0:
                _input.Text = _history[--_back];
                _input.CaretIndex = _input.Text.Length;
                break;
            case Key.Down when _back < _history.Count:
                _back++;
                _input.Text = _back < _history.Count ? _history[_back] : "";
                _input.CaretIndex = _input.Text.Length;
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Write(string line, Color colour) =>
        _lines.Children.Add(new SelectableTextBlock
        {
            Text = line,
            FontFamily = Mono,
            FontSize = 13,
            Foreground = Look.Brush(colour),
            TextWrapping = TextWrapping.Wrap,
        });
}
