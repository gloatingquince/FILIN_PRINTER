using Autodesk.Revit.DB;
using System.ComponentModel;

namespace FILIN.BatchExport.Models;

public sealed class SheetItem : INotifyPropertyChanged
{
    private bool _isSelected = true;
    private string _status = "В очереди";
    private string _details = "";

    public ElementId Id { get; }
    public string Number { get; }
    public string Name { get; }
    public string SizeText { get; }
    public string TitleBlockName { get; }
    public double WidthMm { get; }
    public double HeightMm { get; }
    public ExportPaperFormat PdfPaperFormat { get; }
    public string PdfPaperFormatText { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(nameof(IsSelected)); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(nameof(Status)); }
    }

    public string Details
    {
        get => _details;
        set { _details = value; OnPropertyChanged(nameof(Details)); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private SheetItem(
        ElementId id,
        string number,
        string name,
        string sizeText,
        string titleBlockName,
        double widthMm,
        double heightMm,
        ExportPaperFormat pdfPaperFormat,
        string pdfPaperFormatText)
    {
        Id = id;
        Number = number;
        Name = name;
        SizeText = sizeText;
        TitleBlockName = titleBlockName;
        WidthMm = widthMm;
        HeightMm = heightMm;
        PdfPaperFormat = pdfPaperFormat;
        PdfPaperFormatText = pdfPaperFormatText;
    }

    public static SheetItem Create(Document document, ViewSheet sheet)
    {
        double width = 0;
        double height = 0;
        string titleBlockName = "Не найден";

        var titleBlocks = new FilteredElementCollector(document, sheet.Id)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .WhereElementIsNotElementType()
            .OfType<FamilyInstance>()
            .ToList();

        var measured = titleBlocks
            .Select(block => new
            {
                Block = block,
                Width = ReadSize(block, BuiltInParameter.SHEET_WIDTH),
                Height = ReadSize(block, BuiltInParameter.SHEET_HEIGHT)
            })
            .Where(x => x.Width > 0 && x.Height > 0)
            .OrderByDescending(x => x.Width * x.Height)
            .FirstOrDefault();

        if (measured != null)
        {
            width = measured.Width;
            height = measured.Height;
            ElementType? type = document.GetElement(measured.Block.GetTypeId()) as ElementType;
            titleBlockName = type?.Name ?? measured.Block.Name;
        }
        else
        {
            // Fallback to the actual sheet outline if title-block dimensions are absent.
            BoundingBoxUV outline = sheet.Outline;
            width = outline.Max.U - outline.Min.U;
            height = outline.Max.V - outline.Min.V;
        }

        double widthMm = UnitUtils.ConvertFromInternalUnits(width, UnitTypeId.Millimeters);
        double heightMm = UnitUtils.ConvertFromInternalUnits(height, UnitTypeId.Millimeters);
        string size = widthMm > 0 && heightMm > 0
            ? $"{widthMm:0.#} × {heightMm:0.#} мм"
            : "Не определён";

        (ExportPaperFormat paperFormat, string formatText) = DetectPdfPaperFormat(widthMm, heightMm);

        return new SheetItem(sheet.Id, sheet.SheetNumber, sheet.Name,
            size, titleBlockName, widthMm, heightMm, paperFormat, formatText);
    }


    private static (ExportPaperFormat Format, string Text) DetectPdfPaperFormat(double widthMm, double heightMm)
    {
        if (widthMm <= 0 || heightMm <= 0)
            return (ExportPaperFormat.Default, "Размер листа Revit");

        const double toleranceMm = 2.0;
        var formats = new (ExportPaperFormat Format, string Name, double Width, double Height)[]
        {
            (ExportPaperFormat.ISO_A0, "ISO A0", 841, 1189),
            (ExportPaperFormat.ISO_A1, "ISO A1", 594, 841),
            (ExportPaperFormat.ISO_A2, "ISO A2", 420, 594),
            (ExportPaperFormat.ISO_A3, "ISO A3", 297, 420),
            (ExportPaperFormat.ISO_A4, "ISO A4", 210, 297),
            (ExportPaperFormat.ISO_B1, "ISO B1", 707, 1000),
            (ExportPaperFormat.ISO_B2, "ISO B2", 500, 707),
            (ExportPaperFormat.ISO_B3, "ISO B3", 353, 500),
            (ExportPaperFormat.ISO_B4, "ISO B4", 250, 353),
            (ExportPaperFormat.ANSI_A, "ANSI A", 215.9, 279.4),
            (ExportPaperFormat.ANSI_B, "ANSI B", 279.4, 431.8),
            (ExportPaperFormat.ANSI_C, "ANSI C", 431.8, 558.8),
            (ExportPaperFormat.ANSI_D, "ANSI D", 558.8, 863.6),
            (ExportPaperFormat.ANSI_E, "ANSI E", 863.6, 1117.6),
            (ExportPaperFormat.ARCH_A, "ARCH A", 228.6, 304.8),
            (ExportPaperFormat.ARCH_B, "ARCH B", 304.8, 457.2),
            (ExportPaperFormat.ARCH_C, "ARCH C", 457.2, 609.6),
            (ExportPaperFormat.ARCH_D, "ARCH D", 609.6, 914.4),
            (ExportPaperFormat.ARCH_E, "ARCH E", 914.4, 1219.2),
            (ExportPaperFormat.ARCH_E1, "ARCH E1", 762, 1066.8),
            (ExportPaperFormat.ARCH_E2, "ARCH E2", 660.4, 965.2),
            (ExportPaperFormat.ARCH_E3, "ARCH E3", 685.8, 990.6)
        };

        foreach (var item in formats)
        {
            bool normal = Math.Abs(widthMm - item.Width) <= toleranceMm &&
                          Math.Abs(heightMm - item.Height) <= toleranceMm;
            bool rotated = Math.Abs(widthMm - item.Height) <= toleranceMm &&
                           Math.Abs(heightMm - item.Width) <= toleranceMm;
            if (normal || rotated)
                return (item.Format, item.Name);
        }

        return (ExportPaperFormat.Default, "Пользовательский · размер листа");
    }

    private static double ReadSize(Element element, BuiltInParameter parameter)
    {
        Parameter? value = element.get_Parameter(parameter);
        return value != null && value.HasValue ? value.AsDouble() : 0;
    }

    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
