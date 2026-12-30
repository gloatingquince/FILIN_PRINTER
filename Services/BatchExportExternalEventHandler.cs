using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FILIN.BatchExport.Models;
using FILIN.BatchExport.UI;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace FILIN.BatchExport.Services;

/// <summary>
/// Runs one sheet per ExternalEvent invocation. Returning control to Revit between
/// sheets keeps the modeless progress window responsive and allows cancellation.
/// </summary>
public sealed class BatchExportExternalEventHandler : IExternalEventHandler
{
    private readonly Document _document;
    private readonly List<SheetItem> _sheets;
    private readonly string _outputFolder;
    private readonly bool _exportPdf;
    private readonly bool _exportDwg;
    private readonly PdfColorProfile? _profile;
    private readonly ExportProgressWindow _progress;

    private ExternalEvent? _externalEvent;
    private int _index;
    private int _pdfSuccess;
    private int _dwgSuccess;
    private int _failed;
    private bool _finished;
    private readonly List<string> _errors = new();
    private readonly List<string> _notes = new();

    public BatchExportExternalEventHandler(
        Document document,
        List<SheetItem> sheets,
        string outputFolder,
        bool exportPdf,
        bool exportDwg,
        PdfColorProfile? profile,
        ExportProgressWindow progress)
    {
        _document = document;
        _sheets = sheets;
        _outputFolder = outputFolder;
        _exportPdf = exportPdf;
        _exportDwg = exportDwg;
        _profile = profile is { Enabled: true } ? profile.Clone() : null;
        _progress = progress;
    }

    public void Attach(ExternalEvent externalEvent) => _externalEvent = externalEvent;

    public void Start()
    {
        if (_externalEvent == null)
            throw new InvalidOperationException("ExternalEvent не создан.");

        _externalEvent.Raise();
    }

    public string GetName() => "FILIN Batch Export";

    public void Execute(UIApplication app)
    {
        if (_finished)
            return;

        try
        {
            if (!_document.IsValidObject)
            {
                MarkRemainingCancelled();
                Finish("Документ Revit закрыт. Экспорт остановлен.");
                return;
            }

            if (_progress.CancelRequested)
            {
                MarkRemainingCancelled();
                Finish("Экспорт отменён пользователем.");
                return;
            }

            if (_index >= _sheets.Count)
            {
                Finish("Экспорт завершён.");
                return;
            }

            ProcessSheet(_sheets[_index]);
            _index++;

            if (_index >= _sheets.Count)
            {
                Finish("Экспорт завершён.");
                return;
            }

            ScheduleNextEvent();
        }
        catch (Exception ex)
        {
            _failed++;
            _errors.Add("Ошибка обработчика: " + ex);
            MarkRemainingCancelled();
            Finish("Экспорт остановлен из-за внутренней ошибки.");
        }
    }

    private void ProcessSheet(SheetItem item)
    {
        ViewSheet? sheet = _document.GetElement(item.Id) as ViewSheet;
        if (sheet == null)
        {
            _failed++;
            _progress.SetStatus(item, "Ошибка", "Лист больше не существует или недоступен.");
            _progress.MarkCompleted(item);
            _errors.Add($"{item.Number}: лист не найден.");
            return;
        }

        string baseName = MakeSafeFileName($"{sheet.SheetNumber} - {sheet.Name}");
        baseName = GetUniqueBaseName(_outputFolder, baseName, _exportPdf, _exportDwg);

        var itemNotes = new List<string>();
        var itemErrors = new List<string>();

        if (_exportPdf)
        {
            try
            {
                PdfExportOutcome outcome = ExportPdf(
                    _document,
                    sheet,
                    _outputFolder,
                    baseName,
                    _profile,
                    item.PdfPaperFormat,
                    item.PdfPaperFormatText,
                    (status, details) => _progress.SetStatus(item, status, details));

                if (outcome.Success)
                {
                    _pdfSuccess++;
                    if (!string.IsNullOrWhiteSpace(outcome.Note))
                        itemNotes.Add(outcome.Note);
                }
                else
                {
                    itemErrors.Add("PDF: " + outcome.Error);
                }
            }
            catch (Exception ex)
            {
                itemErrors.Add("PDF: " + ex.Message);
            }
        }

        if (_exportDwg)
        {
            _progress.SetStatus(item, "DWG: экспорт", "Экспорт листа в DWG.");
            try
            {
                if (ExportDwg(_document, sheet, _outputFolder, baseName))
                    _dwgSuccess++;
                else
                    itemErrors.Add("DWG: Revit вернул False.");
            }
            catch (Exception ex)
            {
                itemErrors.Add("DWG: " + ex.Message);
            }
        }

        if (itemErrors.Count > 0)
        {
            _failed++;
            string details = string.Join(" | ", itemErrors);
            _progress.SetStatus(item, itemNotes.Count > 0 ? "Готово с ошибкой" : "Ошибка", details);
            _errors.Add(item.Number + ": " + details);
        }
        else if (itemNotes.Any(x =>
            x.StartsWith("Профиль не применён", StringComparison.Ordinal) ||
            x.Contains("растровых изображений", StringComparison.OrdinalIgnoreCase) ||
            x.Contains("inline-изображениями", StringComparison.OrdinalIgnoreCase) ||
            x.Contains("неподдерживаемых цветовых пространств", StringComparison.OrdinalIgnoreCase)))
        {
            _progress.SetStatus(item, "Готово с предупреждением", string.Join(" | ", itemNotes));
        }
        else
        {
            _progress.SetStatus(item, "Готово", string.Join(" | ", itemNotes));
        }

        if (itemNotes.Count > 0)
            _notes.Add(item.Number + ": " + string.Join("; ", itemNotes));

        _progress.MarkCompleted(item);
    }

    private void ScheduleNextEvent()
    {
        _progress.Dispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() =>
            {
                if (_finished || _externalEvent == null)
                    return;

                try
                {
                    _externalEvent.Raise();
                }
                catch (Exception ex)
                {
                    _failed++;
                    _errors.Add("Не удалось продолжить экспорт: " + ex.Message);
                    MarkRemainingCancelled();
                    Finish("Экспорт остановлен.");
                }
            }));
    }

    private void MarkRemainingCancelled()
    {
        for (int i = _index; i < _sheets.Count; i++)
            _progress.SetStatus(_sheets[i], "Отменено", "Не обрабатывался по запросу пользователя или из-за остановки.");
    }

    private void Finish(string heading)
    {
        if (_finished)
            return;

        _finished = true;
        string summary = heading + Environment.NewLine + Environment.NewLine + BuildSummaryBody();
        _progress.Finish(summary);

        ExternalEvent? eventToDispose = _externalEvent;
        _externalEvent = null;
        if (eventToDispose != null)
        {
            _progress.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                try { eventToDispose.Dispose(); } catch { }
            }));
        }

        var dialog = new TaskDialog("FILIN Batch Export")
        {
            MainInstruction = heading,
            MainContent = BuildSummaryBody(),
            ExpandedContent = string.Join(Environment.NewLine, _errors.Concat(_notes).Take(100))
        };
        dialog.Show();
    }

    private string BuildSummaryBody()
    {
        int cancelled = Math.Max(0, _sheets.Count - _progress.CompletedCount);
        return $"PDF: {_pdfSuccess}\nDWG: {_dwgSuccess}\nЛисты с ошибками: {_failed}\nНе обработано: {cancelled}\n\nПапка: {_outputFolder}";
    }

    private static PdfExportOutcome ExportPdf(
        Document document,
        ViewSheet sheet,
        string outputFolder,
        string baseName,
        PdfColorProfile? profile,
        ExportPaperFormat paperFormat,
        string paperFormatText,
        Action<string, string> setStatus)
    {
        string tempFolder = Path.Combine(outputFolder, ".filin_tmp_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);

        try
        {
            setStatus("PDF: экспорт", $"Автоформат: {paperFormatText}; размер {sheet.SheetNumber}.");
            using (var options = new PDFExportOptions())
            {
                options.Combine = true;
                options.FileName = baseName;
                options.PaperFormat = paperFormat; // Known standard size or Revit Use Sheet Size for custom formats.
                options.PaperOrientation = PageOrientationType.Auto;
                options.ColorDepth = ColorDepthType.Color;
                options.StopOnError = true;

                bool exported = document.Export(tempFolder, new List<ElementId> { sheet.Id }, options);
                if (!exported)
                    return new PdfExportOutcome(false, "", "Revit вернул False при экспорте PDF.");
            }

            string? sourcePdf = Path.Combine(tempFolder, baseName + ".pdf");
            if (!File.Exists(sourcePdf))
                sourcePdf = Directory.EnumerateFiles(tempFolder, "*.pdf", SearchOption.TopDirectoryOnly).FirstOrDefault();

            if (sourcePdf == null || !File.Exists(sourcePdf))
                return new PdfExportOutcome(false, "", "После экспорта Revit PDF-файл не найден.");

            string finalPdf = Path.Combine(outputFolder, baseName + ".pdf");
            if (profile is { Enabled: true })
            {
                setStatus("PDF: обработка цветов", "Применение RGB-профиля к векторным элементам.");
                string processedPdf = Path.Combine(tempFolder, baseName + ".processed.pdf");
                try
                {
                    PdfProcessingResult processing = PdfColorProcessor.ConvertFile(sourcePdf, processedPdf, profile);
                    File.Move(processedPdf, finalPdf, true);

                    string note = $"Цветовой профиль: чёрный операторов {processing.ConvertedColorOperators}, исключений сохранено {processing.PreservedColorOperators}";
                    if (processing.RasterImagesNotProcessed > 0)
                        note += $", растровых изображений не изменено {processing.RasterImagesNotProcessed}";
                    if (processing.ContentStreamsSkippedForInlineImages > 0)
                        note += $", потоков с inline-изображениями пропущено {processing.ContentStreamsSkippedForInlineImages}";
                    if (processing.UnsupportedColorOperators > 0)
                        note += $", операторов неподдерживаемых цветовых пространств оставлено без изменения {processing.UnsupportedColorOperators}";
                    if (processing.Warnings.Count > 0)
                        note += ". " + string.Join(" ", processing.Warnings);

                    return new PdfExportOutcome(true, note, "");
                }
                catch (Exception ex)
                {
                    File.Copy(sourcePdf, finalPdf, true);
                    return new PdfExportOutcome(true,
                        "Профиль не применён: PDF сохранён с исходными цветами. " + ex.Message,
                        "");
                }
            }

            File.Copy(sourcePdf, finalPdf, true);
            return new PdfExportOutcome(true, "PDF сохранён без преобразования цветов.", "");
        }
        finally
        {
            try { Directory.Delete(tempFolder, true); } catch { }
        }
    }

    private static bool ExportDwg(Document document, ViewSheet sheet, string outputFolder, string baseName)
    {
        var options = new DWGExportOptions();
        return document.Export(outputFolder, baseName, new List<ElementId> { sheet.Id }, options);
    }

    private static string MakeSafeFileName(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
            name = name.Replace(invalid, '_');
        return name.Trim().TrimEnd('.');
    }

    private static string GetUniqueBaseName(string folder, string name, bool pdf, bool dwg)
    {
        string candidate = name;
        int index = 1;
        while (true)
        {
            bool exists = (pdf && File.Exists(Path.Combine(folder, candidate + ".pdf"))) ||
                          (dwg && File.Exists(Path.Combine(folder, candidate + ".dwg")));
            if (!exists) return candidate;
            candidate = $"{name} ({index++})";
        }
    }

    private sealed record PdfExportOutcome(bool Success, string Note, string Error);
}
