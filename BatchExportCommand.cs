using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using FILIN.BatchExport.Models;
using FILIN.BatchExport.Services;
using FILIN.BatchExport.UI;
using System.IO;
using System.Linq;

namespace FILIN.BatchExport;

[Transaction(TransactionMode.Manual)]
public sealed class BatchExportCommand : IExternalCommand
{
    public Result Execute(
        ExternalCommandData commandData,
        ref string message,
        ElementSet elements)
    {
        Document document = commandData.Application.ActiveUIDocument.Document;
        if (document.IsFamilyDocument)
        {
            TaskDialog.Show("FILIN Batch Export", "Команда доступна только в проектном документе Revit.");
            return Result.Cancelled;
        }

        List<SheetItem> sheets = new FilteredElementCollector(document)
            .OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>()
            .Where(x => !x.IsTemplate && x.CanBePrinted)
            .Select(x => SheetItem.Create(document, x))
            .OrderBy(x => x.Number, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (sheets.Count == 0)
        {
            TaskDialog.Show("FILIN Batch Export", "В проекте не найдены печатаемые листы.");
            return Result.Cancelled;
        }

        var profileStore = new ProfileStore();
        string defaultFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "FILIN Export");

        var selectionWindow = new BatchExportWindow(sheets, defaultFolder, profileStore);
        if (selectionWindow.ShowDialog() != true)
            return Result.Cancelled;

        try
        {
            Directory.CreateDirectory(selectionWindow.OutputFolder);

            List<SheetItem> selected = selectionWindow.SelectedSheets;
            var progress = new ExportProgressWindow(selected);
            var handler = new BatchExportExternalEventHandler(
                document,
                selected,
                selectionWindow.OutputFolder,
                selectionWindow.ExportPdf,
                selectionWindow.ExportDwg,
                selectionWindow.ApplyColorProfile ? selectionWindow.SelectedProfile : null,
                progress);

            ExternalEvent externalEvent = ExternalEvent.Create(handler);
            handler.Attach(externalEvent);

            // Keep the handler and the ExternalEvent alive while the modeless window is open.
            progress.Tag = handler;
            progress.Show();
            handler.Start();

            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            TaskDialog.Show("FILIN Batch Export", "Не удалось запустить экспорт:\n" + ex.Message);
            return Result.Failed;
        }
    }
}
