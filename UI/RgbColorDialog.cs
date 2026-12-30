using MessageBox = System.Windows.MessageBox;
using FILIN.BatchExport.Models;
using System.Windows;
using System.Windows.Controls;

namespace FILIN.BatchExport.UI;

public sealed class RgbColorDialog : Window
{
    private readonly TextBox _name = new() { Text = "Цвет", Width = 230 };
    private readonly TextBox _r = new() { Text = "255", Width = 60 };
    private readonly TextBox _g = new() { Text = "0", Width = 60 };
    private readonly TextBox _b = new() { Text = "0", Width = 60 };

    public RgbColor? Result { get; private set; }

    public RgbColorDialog()
    {
        Title = "Добавить RGB-исключение";
        Width = 390;
        Height = 250;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new StackPanel { Margin = new Thickness(18) };
        Content = root;
        root.Children.Add(new TextBlock { Text = "Название цвета", Margin = new Thickness(0, 0, 0, 4) });
        root.Children.Add(_name);
        root.Children.Add(new TextBlock { Text = "Код RGB (каждый канал от 0 до 255)", Margin = new Thickness(0, 14, 0, 4) });

        var channels = new StackPanel { Orientation = Orientation.Horizontal };
        channels.Children.Add(Channel("R", _r));
        channels.Children.Add(Channel("G", _g));
        channels.Children.Add(Channel("B", _b));
        root.Children.Add(channels);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0)
        };
        var cancel = new Button { Content = "Отмена", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) => DialogResult = false;
        var add = new Button { Content = "Добавить", Padding = new Thickness(14, 6, 14, 6), IsDefault = true };
        add.Click += Add_Click;
        buttons.Children.Add(cancel);
        buttons.Children.Add(add);
        root.Children.Add(buttons);
    }

    private static FrameworkElement Channel(string label, TextBox input)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 3) });
        panel.Children.Add(input);
        return panel;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!TryChannel(_r.Text, out int r) || !TryChannel(_g.Text, out int g) || !TryChannel(_b.Text, out int b))
        {
            MessageBox.Show(this, "Значения R, G и B должны быть целыми числами от 0 до 255.", "FILIN", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = new RgbColor
        {
            Name = string.IsNullOrWhiteSpace(_name.Text) ? "Цвет" : _name.Text.Trim(),
            R = r, G = g, B = b
        };
        DialogResult = true;
    }

    private static bool TryChannel(string text, out int value) =>
        int.TryParse(text, out value) && value >= 0 && value <= 255;
}
