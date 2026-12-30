using FILIN.BatchExport.Models;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace FILIN.BatchExport.UI;

public sealed class ExportProgressWindow : Window
{
    private readonly ObservableCollection<SheetItem> _rows;
    private readonly ProgressBar _progress = new() { Height = 18, Minimum = 0 };
    private readonly TextBlock _summary = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _cancel = new() { Content = "Отменить после текущего листа", Padding = new Thickness(14, 6, 14, 6) };
    private int _completed;
    private bool _finished;

    public bool CancelRequested { get; private set; }
    public int CompletedCount => _completed;

    public ExportProgressWindow(List<SheetItem> sheets)
    {
        _rows = new ObservableCollection<SheetItem>(sheets);
        Title = "FILIN Batch Export · Выполнение";
        Width = 960;
        Height = 580;
        MinWidth = 780;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new DockPanel { Margin = new Thickness(16) };
        Content = root;

        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        _progress.Maximum = sheets.Count;
        footer.Children.Add(_progress);
        footer.Children.Add(_summary);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        _cancel.Click += (_, _) => RequestCancel();
        Closing += (_, e) =>
        {
            if (!_finished)
            {
                e.Cancel = true;
                RequestCancel();
            }
        };
        actions.Children.Add(_cancel);
        footer.Children.Add(actions);

        var heading = new TextBlock
        {
            Text = "Экспорт листов",
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 12)
        };
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);

        var grid = new DataGrid
        {
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            IsReadOnly = true,
            ItemsSource = _rows,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Номер", Binding = new System.Windows.Data.Binding(nameof(SheetItem.Number)), Width = 100 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Лист", Binding = new System.Windows.Data.Binding(nameof(SheetItem.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Статус", Binding = new System.Windows.Data.Binding(nameof(SheetItem.Status)), Width = 190 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Результат", Binding = new System.Windows.Data.Binding(nameof(SheetItem.Details)), Width = 310 });
        root.Children.Add(grid);

        UpdateSummary();
    }

    public void SetStatus(SheetItem item, string status, string details = "")
    {
        item.Status = status;
        item.Details = details;
        UpdateSummary();
    }

    public void MarkCompleted(SheetItem item)
    {
        _completed++;
        _progress.Value = _completed;
        UpdateSummary();
    }

    public void Finish(string message)
    {
        _finished = true;
        _cancel.Visibility = Visibility.Collapsed;
        _summary.Text = message;
        Close();
    }

    private void RequestCancel()
    {
        CancelRequested = true;
        _cancel.Content = "Ожидание завершения текущего листа…";
        _cancel.IsEnabled = false;
        _summary.Text = "Отмена запрошена. Текущий лист будет завершён.";
    }

    private void UpdateSummary() =>
        _summary.Text = $"Обработано листов: {_completed} из {_rows.Count}";
}
