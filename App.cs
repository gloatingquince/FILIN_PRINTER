using Autodesk.Revit.UI;
using System.Reflection;

namespace FILIN.BatchExport;

public sealed class App : IExternalApplication
{
    public Result OnStartup(UIControlledApplication application)
    {
        DependencyLoader.Register();

        const string tabName = "FILIN";
        try { application.CreateRibbonTab(tabName); }
        catch { /* The tab may already exist. */ }

        RibbonPanel panel = application.CreateRibbonPanel(tabName, "Экспорт");
        var button = new PushButtonData(
            "FILINBatchExport",
            "Batch\nExport",
            Assembly.GetExecutingAssembly().Location,
            "FILIN.BatchExport.BatchExportCommand")
        {
            ToolTip = "Пакетный экспорт листов в PDF и DWG. Автоматический формат по размеру листа."
        };

        panel.AddItem(button);
        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
}
