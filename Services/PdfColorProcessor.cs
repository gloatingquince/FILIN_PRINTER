using iTextSharp.text.pdf;
using System.Globalization;
using System.Text;
using FILIN.BatchExport.Models;

namespace FILIN.BatchExport.Services;

public sealed class PdfProcessingResult
{
    public int ConvertedColorOperators { get; set; }
    public int PreservedColorOperators { get; set; }
    public int RasterImagesNotProcessed { get; set; }
    public int ContentStreamsSkippedForInlineImages { get; set; }
    public int UnsupportedColorOperators { get; set; }
    public List<string> Warnings { get; } = new();
}

/// <summary>
/// Post-processes PDF page/Form/tiling-pattern content streams.
/// Exact RGB exceptions remain unchanged. Other vector colour operators are rewritten to black.
/// Raster image samples are left untouched.
/// </summary>
public static class PdfColorProcessor
{
    public static PdfProcessingResult ConvertFile(
        string inputPath,
        string outputPath,
        PdfColorProfile profile)
    {
        if (!File.Exists(inputPath))
            throw new FileNotFoundException("Исходный PDF не найден.", inputPath);

        var result = new PdfProcessingResult();
        if (!profile.Enabled)
        {
            File.Copy(inputPath, outputPath, true);
            return result;
        }

        using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        var reader = new PdfReader(inputPath);
        PdfStamper? stamper = null;
        try
        {
            // Create the stamper before stream modifications so changed indirect objects
            // are written back by iTextSharp when the document is closed.
            stamper = new PdfStamper(reader, output);
            var processedStreams = new HashSet<PrStream>(ReferenceComparer<PrStream>.Instance);

            for (int pageNumber = 1; pageNumber <= reader.NumberOfPages; pageNumber++)
            {
                PdfDictionary page = reader.GetPageN(pageNumber);
                PdfDictionary? resources = GetInheritedResources(page);
                ProcessContents(page.Get(PdfName.CONTENTS), resources, profile, result, processedStreams);

                if (resources != null)
                    ProcessResources(reader, resources, profile, result, processedStreams);
            }

            stamper.Close();
            stamper = null;
        }
        catch
        {
            try { stamper?.Close(); } catch { }
            throw;
        }
        finally
        {
            try { reader.Close(); } catch { }
        }

        if (result.RasterImagesNotProcessed > 0)
            result.Warnings.Add($"Растровых изображений, оставленных без изменения: {result.RasterImagesNotProcessed}.");
        if (result.ContentStreamsSkippedForInlineImages > 0)
            result.Warnings.Add($"Content streams с inline-изображениями оставлены полностью без изменений: {result.ContentStreamsSkippedForInlineImages}. Это сделано для защиты бинарных данных изображения.");

        return result;
    }

    private static void ProcessContents(
        PdfObject? contentsObject,
        PdfDictionary? inheritedResources,
        PdfColorProfile profile,
        PdfProcessingResult result,
        HashSet<PrStream> processed)
    {
        PdfObject? resolved = contentsObject == null ? null : PdfReader.GetPdfObject(contentsObject);
        if (resolved is PrStream stream)
        {
            ProcessStream(stream, inheritedResources, profile, result, processed);
            return;
        }

        if (resolved is PdfArray array)
        {
            for (int i = 0; i < array.Size; i++)
            {
                PdfObject? item = PdfReader.GetPdfObject(array.GetPdfObject(i));
                if (item is PrStream contentStream)
                    ProcessStream(contentStream, inheritedResources, profile, result, processed);
            }
        }
    }

    private static void ProcessResources(
        PdfReader reader,
        PdfDictionary resources,
        PdfColorProfile profile,
        PdfProcessingResult result,
        HashSet<PrStream> processed)
    {
        PdfDictionary? xObjects = ResolveDictionary(resources.Get(PdfName.XOBJECT));
        if (xObjects != null)
        {
            foreach (PdfName key in xObjects.Keys)
            {
                PdfObject? value = PdfReader.GetPdfObject(xObjects.Get(key));
                if (value is not PrStream stream)
                    continue;

                PdfName? subtype = stream.GetAsName(PdfName.SUBTYPE);
                if (PdfName.FORM.Equals(subtype))
                {
                    PdfDictionary? nestedResources = ResolveDictionary(stream.Get(PdfName.RESOURCES)) ?? resources;
                    ProcessStream(stream, nestedResources, profile, result, processed);
                    if (nestedResources != null && !ReferenceEquals(nestedResources, resources))
                        ProcessResources(reader, nestedResources, profile, result, processed);
                }
                else if (PdfName.IMAGE.Equals(subtype))
                {
                    // Recoloring raster samples is intentionally not part of this vector operator pass.
                    if (processed.Add(stream))
                        result.RasterImagesNotProcessed++;
                }
            }
        }

        PdfDictionary? patterns = ResolveDictionary(resources.Get(new PdfName("Pattern")));
        if (patterns != null)
        {
            foreach (PdfName key in patterns.Keys)
            {
                PdfObject? value = PdfReader.GetPdfObject(patterns.Get(key));
                if (value is not PrStream patternStream)
                    continue;

                PdfNumber? patternType = patternStream.GetAsNumber(new PdfName("PatternType"));
                if (patternType?.IntValue == 1)
                {
                    PdfDictionary? nestedResources = ResolveDictionary(patternStream.Get(PdfName.RESOURCES)) ?? resources;
                    ProcessStream(patternStream, nestedResources, profile, result, processed);
                    if (nestedResources != null && !ReferenceEquals(nestedResources, resources))
                        ProcessResources(reader, nestedResources, profile, result, processed);
                }
            }
        }

    }

    private static PdfDictionary? GetInheritedResources(PdfDictionary page)
    {
        PdfDictionary? current = page;
        while (current != null)
        {
            PdfDictionary? resources = ResolveDictionary(current.Get(PdfName.RESOURCES));
            if (resources != null)
                return resources;
            current = ResolveDictionary(current.Get(PdfName.PARENT));
        }
        return null;
    }

    private static PdfDictionary? ResolveDictionary(PdfObject? obj)
        => obj == null ? null : PdfReader.GetPdfObject(obj) as PdfDictionary;

    private static void ProcessStream(
        PrStream stream,
        PdfDictionary? inheritedResources,
        PdfColorProfile profile,
        PdfProcessingResult result,
        HashSet<PrStream> processed)
    {
        if (!processed.Add(stream))
            return;

        byte[] source = PdfReader.GetStreamBytes(stream);
        PdfDictionary? streamResources = ResolveDictionary(stream.Get(PdfName.RESOURCES)) ?? inheritedResources;
        var colorSpaces = BuildColorSpaceMap(streamResources);
        RewriteResult rewritten = PdfContentRewriter.Rewrite(source, profile, colorSpaces);

        result.ConvertedColorOperators += rewritten.Converted;
        result.PreservedColorOperators += rewritten.Preserved;
        result.RasterImagesNotProcessed += rewritten.InlineImages;
        result.ContentStreamsSkippedForInlineImages += rewritten.InlineImageStreamsSkipped;
        result.UnsupportedColorOperators += rewritten.Unsupported;

        if (rewritten.Changed)
            stream.SetData(rewritten.Bytes);
    }

    private static Dictionary<string, ColorSpaceInfo> BuildColorSpaceMap(PdfDictionary? resources)
    {
        var map = new Dictionary<string, ColorSpaceInfo>(StringComparer.Ordinal)
        {
            ["/DeviceGray"] = ColorSpaceInfo.Gray,
            ["/DeviceRGB"] = ColorSpaceInfo.Rgb,
            ["/DeviceCMYK"] = ColorSpaceInfo.Cmyk,
            ["/Pattern"] = ColorSpaceInfo.PatternUnknown
        };

        PdfDictionary? colorSpaces = resources == null
            ? null
            : ResolveDictionary(resources.Get(new PdfName("ColorSpace")));
        if (colorSpaces == null)
            return map;

        foreach (PdfName key in colorSpaces.Keys)
        {
            PdfObject? value = PdfReader.GetPdfObject(colorSpaces.Get(key));
            map[key.ToString()] = ParseColorSpace(value);
        }
        return map;
    }

    private static ColorSpaceInfo ParseColorSpace(PdfObject? value)
    {
        if (value is PdfName name)
        {
            return name.ToString() switch
            {
                "/DeviceGray" or "/G" => ColorSpaceInfo.Gray,
                "/DeviceRGB" or "/RGB" => ColorSpaceInfo.Rgb,
                "/DeviceCMYK" or "/CMYK" => ColorSpaceInfo.Cmyk,
                "/Pattern" => ColorSpaceInfo.PatternUnknown,
                _ => ColorSpaceInfo.Unknown
            };
        }

        if (value is PdfArray array && array.Size > 0)
        {
            PdfObject? first = PdfReader.GetPdfObject(array.GetPdfObject(0));
            if (first is not PdfName firstName)
                return ColorSpaceInfo.Unknown;

            string type = firstName.ToString();
            if (type == "/ICCBased" && array.Size > 1)
            {
                PdfDictionary? icc = ResolveDictionary(array.GetPdfObject(1));
                int n = icc?.GetAsNumber(new PdfName("N"))?.IntValue ?? 0;
                // ICC components are treated as nominal device components. This is
                // a channel-level approximation, not an ICC color-managed conversion.
                return n switch { 1 => ColorSpaceInfo.Gray, 3 => ColorSpaceInfo.Rgb, 4 => ColorSpaceInfo.Cmyk, _ => ColorSpaceInfo.Unknown };
            }

            if (type == "/Pattern" && array.Size > 1)
            {
                ColorSpaceInfo baseSpace = ParseColorSpace(PdfReader.GetPdfObject(array.GetPdfObject(1)));
                return baseSpace.Kind switch
                {
                    ColorSpaceKind.Gray => ColorSpaceInfo.PatternGray,
                    ColorSpaceKind.Rgb => ColorSpaceInfo.PatternRgb,
                    ColorSpaceKind.Cmyk => ColorSpaceInfo.PatternCmyk,
                    _ => ColorSpaceInfo.PatternUnknown
                };
            }
        }

        // Separation and DeviceN require evaluation of PDF tint-transform functions.
        // They are safely forced to black by the generic sc/scn fallback.
        return ColorSpaceInfo.Unknown;
    }

    private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly ReferenceComparer<T> Instance = new();
        public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
        public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }
}

internal enum ColorSpaceKind { Gray, Rgb, Cmyk, PatternGray, PatternRgb, PatternCmyk, PatternUnknown, Unknown }

internal readonly record struct ColorSpaceInfo(ColorSpaceKind Kind)
{
    public static ColorSpaceInfo Gray => new(ColorSpaceKind.Gray);
    public static ColorSpaceInfo Rgb => new(ColorSpaceKind.Rgb);
    public static ColorSpaceInfo Cmyk => new(ColorSpaceKind.Cmyk);
    public static ColorSpaceInfo PatternGray => new(ColorSpaceKind.PatternGray);
    public static ColorSpaceInfo PatternRgb => new(ColorSpaceKind.PatternRgb);
    public static ColorSpaceInfo PatternCmyk => new(ColorSpaceKind.PatternCmyk);
    public static ColorSpaceInfo PatternUnknown => new(ColorSpaceKind.PatternUnknown);
    public static ColorSpaceInfo Unknown => new(ColorSpaceKind.Unknown);
}

internal sealed class RewriteResult
{
    public required byte[] Bytes { get; init; }
    public bool Changed { get; init; }
    public int Converted { get; init; }
    public int Preserved { get; init; }
    public int InlineImages { get; init; }
    public int InlineImageStreamsSkipped { get; init; }
    public int Unsupported { get; init; }
}

internal static class PdfContentRewriter
{
    private static readonly HashSet<string> Operators = new(StringComparer.Ordinal)
    {
        "q", "Q", "g", "G", "rg", "RG", "k", "K",
        "cs", "CS", "sc", "scn", "SC", "SCN", "BI", "ID", "EI",
        "cm", "w", "J", "j", "M", "d", "ri", "i", "gs", "m", "l", "c", "v", "y", "h", "re",
        "S", "s", "f", "F", "f*", "B", "B*", "b", "b*", "n", "W", "W*",
        "BT", "ET", "Tc", "Tw", "Tz", "TL", "Tf", "Tr", "Ts", "Td", "TD", "Tm", "T*", "Tj", "TJ", "sh", "Do",
        "MP", "DP", "BMC", "BDC", "EMC", "BX", "EX", "d0", "d1"
    };

    public static RewriteResult Rewrite(
        byte[] bytes,
        PdfColorProfile profile,
        IReadOnlyDictionary<string, ColorSpaceInfo> colorSpaces)
    {
        string source = Encoding.Latin1.GetString(bytes);
         List<PdfToken> tokens = PdfTokenizer.Tokenize(source, out int inlineImages);
        if (inlineImages > 0)
        {
            return new RewriteResult
            {
                Bytes = bytes,
                Changed = false,
                Converted = 0,
                Preserved = 0,
                InlineImages = inlineImages,
                InlineImageStreamsSkipped = 1
            };
        }

        var edits = new List<TextEdit>();
        int converted = 0;
        int preserved = 0;
        int unsupported = 0;
        ColorSpaceInfo fill = ColorSpaceInfo.Gray;
        ColorSpaceInfo stroke = ColorSpaceInfo.Gray;
        var stack = new Stack<(ColorSpaceInfo Fill, ColorSpaceInfo Stroke)>();

        for (int i = 0; i < tokens.Count; i++)
        {
            PdfToken token = tokens[i];
            if (!token.IsWord || !Operators.Contains(token.Value))
                continue;

            switch (token.Value)
            {
                case "q":
                    stack.Push((fill, stroke));
                    break;
                case "Q":
                    if (stack.Count > 0)
                    {
                        (fill, stroke) = stack.Pop();
                    }
                    break;
                case "cs":
                    if (i > 0 && tokens[i - 1].IsName && colorSpaces.TryGetValue(tokens[i - 1].Value, out var fillSpace))
                        fill = fillSpace;
                    else
                        fill = ColorSpaceInfo.Unknown;
                    break;
                case "CS":
                    if (i > 0 && tokens[i - 1].IsName && colorSpaces.TryGetValue(tokens[i - 1].Value, out var strokeSpace))
                        stroke = strokeSpace;
                    else
                        stroke = ColorSpaceInfo.Unknown;
                    break;
                case "g":
                    ProcessDeviceColor(tokens, i, 1, ColorOperatorKind.GrayFill, profile, edits, ref fill, ref converted, ref preserved);
                    break;
                case "G":
                    ProcessDeviceColor(tokens, i, 1, ColorOperatorKind.GrayStroke, profile, edits, ref stroke, ref converted, ref preserved);
                    break;
                case "rg":
                    ProcessDeviceColor(tokens, i, 3, ColorOperatorKind.RgbFill, profile, edits, ref fill, ref converted, ref preserved);
                    break;
                case "RG":
                    ProcessDeviceColor(tokens, i, 3, ColorOperatorKind.RgbStroke, profile, edits, ref stroke, ref converted, ref preserved);
                    break;
                case "k":
                    ProcessDeviceColor(tokens, i, 4, ColorOperatorKind.CmykFill, profile, edits, ref fill, ref converted, ref preserved);
                    break;
                case "K":
                    ProcessDeviceColor(tokens, i, 4, ColorOperatorKind.CmykStroke, profile, edits, ref stroke, ref converted, ref preserved);
                    break;
                case "sc":
                case "scn":
                    ProcessCurrentSpaceColor(tokens, i, false, fill, profile, edits, ref fill, ref converted, ref preserved, ref unsupported);
                    break;
                case "SC":
                case "SCN":
                    ProcessCurrentSpaceColor(tokens, i, true, stroke, profile, edits, ref stroke, ref converted, ref preserved, ref unsupported);
                    break;
            }
        }

        if (edits.Count == 0)
        {
            return new RewriteResult { Bytes = bytes, Changed = false, Converted = converted, Preserved = preserved, InlineImages = inlineImages, Unsupported = unsupported };
        }

        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        var output = new StringBuilder(source.Length + edits.Sum(x => x.Replacement.Length));
        int cursor = 0;
        foreach (TextEdit edit in edits)
        {
            if (edit.Start < cursor)
                continue;
            output.Append(source, cursor, edit.Start - cursor);
            output.Append(edit.Replacement);
            cursor = edit.End;
        }
        output.Append(source, cursor, source.Length - cursor);

        return new RewriteResult
        {
            Bytes = Encoding.Latin1.GetBytes(output.ToString()),
            Changed = true,
            Converted = converted,
            Preserved = preserved,
            InlineImages = inlineImages,
            Unsupported = unsupported
        };
    }

    private static void ProcessDeviceColor(
        List<PdfToken> tokens,
        int opIndex,
        int componentCount,
        ColorOperatorKind kind,
        PdfColorProfile profile,
        List<TextEdit> edits,
        ref ColorSpaceInfo current,
        ref int converted,
        ref int preserved)
    {
        if (!TryGetNumbers(tokens, opIndex, componentCount, out int first, out double[] values))
            return;

        RgbByte color = kind switch
        {
            ColorOperatorKind.GrayFill or ColorOperatorKind.GrayStroke => GrayToRgb(values[0]),
            ColorOperatorKind.RgbFill or ColorOperatorKind.RgbStroke => ValuesToRgb(values[0], values[1], values[2]),
            _ => CmykToRgb(values[0], values[1], values[2], values[3])
        };

        bool isException = IsException(profile, color);
        if (isException)
        {
            preserved++;
        }
        else
        {
            string replacement = kind switch
            {
                ColorOperatorKind.GrayFill => "0 g",
                ColorOperatorKind.GrayStroke => "0 G",
                ColorOperatorKind.RgbFill => "0 0 0 rg",
                ColorOperatorKind.RgbStroke => "0 0 0 RG",
                ColorOperatorKind.CmykFill => "0 0 0 1 k",
                _ => "0 0 0 1 K"
            };
            AddEdit(tokens, first, opIndex, replacement, edits);
            converted++;
        }

        current = kind switch
        {
            ColorOperatorKind.GrayFill or ColorOperatorKind.GrayStroke => ColorSpaceInfo.Gray,
            ColorOperatorKind.RgbFill or ColorOperatorKind.RgbStroke => ColorSpaceInfo.Rgb,
            _ => ColorSpaceInfo.Cmyk
        };
    }

    private static void ProcessCurrentSpaceColor(
        List<PdfToken> tokens,
        int opIndex,
        bool strokeOperator,
        ColorSpaceInfo space,
        PdfColorProfile profile,
        List<TextEdit> edits,
        ref ColorSpaceInfo current,
        ref int converted,
        ref int preserved,
        ref int unsupported)
    {
        bool isPattern = space.Kind is ColorSpaceKind.PatternGray or ColorSpaceKind.PatternRgb or ColorSpaceKind.PatternCmyk;
        bool isPatternUnknown = space.Kind is ColorSpaceKind.PatternUnknown;
        bool patternHasName = isPattern || isPatternUnknown;
        int componentCount = space.Kind switch
        {
            ColorSpaceKind.Gray or ColorSpaceKind.PatternGray => 1,
            ColorSpaceKind.Rgb or ColorSpaceKind.PatternRgb => 3,
            ColorSpaceKind.Cmyk or ColorSpaceKind.PatternCmyk => 4,
            _ => 0
        };

        int nameIndex = -1;
        if (patternHasName && opIndex > 0 && tokens[opIndex - 1].IsName)
            nameIndex = opIndex - 1;

        if (isPatternUnknown && nameIndex >= 0)
        {
            // A colored tiling pattern defines its own colors inside the pattern stream.
            // Its stream is traversed recursively, so the pattern selection stays intact.
            return;
        }

        if (componentCount == 0)
        {
            // Colored Pattern spaces define their color in the pattern stream,
            // which is processed recursively. Other custom spaces (for example
            // Separation/DeviceN) need tint-transform evaluation to map to RGB;
            // leave them intact rather than writing an invalid operator sequence.
            if (!isPatternUnknown)
                unsupported++;
            return;
        }

        int numericEnd = nameIndex >= 0 ? nameIndex : opIndex;
        if (!TryGetNumbers(tokens, numericEnd, componentCount, out int first, out double[] values))
        {
            if (space.Kind == ColorSpaceKind.PatternUnknown)
                return;
            return;
        }

        RgbByte color = space.Kind switch
        {
            ColorSpaceKind.Gray or ColorSpaceKind.PatternGray => GrayToRgb(values[0]),
            ColorSpaceKind.Rgb or ColorSpaceKind.PatternRgb => ValuesToRgb(values[0], values[1], values[2]),
            _ => CmykToRgb(values[0], values[1], values[2], values[3])
        };

        if (IsException(profile, color))
        {
            preserved++;
            return;
        }

        string components = space.Kind switch
        {
            ColorSpaceKind.Gray or ColorSpaceKind.PatternGray => "0",
            ColorSpaceKind.Rgb or ColorSpaceKind.PatternRgb => "0 0 0",
            _ => "0 0 0 1"
        };

        if (nameIndex >= 0)
        {
            string patternName = tokens[nameIndex].Value;
            AddEdit(tokens, first, opIndex, components + " " + patternName + " " + tokens[opIndex].Value, edits);
        }
        else
        {
            AddEdit(tokens, first, opIndex, components + " " + tokens[opIndex].Value, edits);
        }
        converted++;
        current = space;
    }

    private static int FindOperandsStart(List<PdfToken> tokens, int opIndex)
    {
        for (int i = opIndex - 1; i >= 0; i--)
        {
            if (tokens[i].IsWord && Operators.Contains(tokens[i].Value))
                return i + 1;
        }
        return 0;
    }

    private static void AddEdit(List<PdfToken> tokens, int firstOperand, int opIndex, string replacement, List<TextEdit> edits)
    {
        edits.Add(new TextEdit(tokens[firstOperand].Start, tokens[opIndex].End, replacement));
    }

    private static bool TryGetNumbers(List<PdfToken> tokens, int opIndex, int count, out int first, out double[] values)
    {
        first = opIndex - count;
        values = new double[count];
        if (first < 0)
            return false;

        for (int i = 0; i < count; i++)
        {
            if (!tokens[first + i].IsNumber ||
                !double.TryParse(tokens[first + i].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                return false;
        }
        return true;
    }

    private static bool IsException(PdfColorProfile profile, RgbByte color) =>
        profile.Exceptions.Any(x => x.R == color.R && x.G == color.G && x.B == color.B);

    private static RgbByte GrayToRgb(double gray)
    {
        byte value = ToByte(gray);
        return new RgbByte(value, value, value);
    }

    private static RgbByte ValuesToRgb(double r, double g, double b) =>
        new(ToByte(r), ToByte(g), ToByte(b));

    private static RgbByte CmykToRgb(double c, double m, double y, double k)
    {
        c = Clamp(c); m = Clamp(m); y = Clamp(y); k = Clamp(k);
        return new RgbByte(
            ToByte((1 - c) * (1 - k)),
            ToByte((1 - m) * (1 - k)),
            ToByte((1 - y) * (1 - k)));
    }

    private static byte ToByte(double value) => (byte)Math.Round(Clamp(value) * 255.0, MidpointRounding.AwayFromZero);
    private static double Clamp(double value) => Math.Max(0, Math.Min(1, value));

    private enum ColorOperatorKind { GrayFill, GrayStroke, RgbFill, RgbStroke, CmykFill, CmykStroke }
    private readonly record struct RgbByte(byte R, byte G, byte B);
    private readonly record struct TextEdit(int Start, int End, string Replacement);
}

internal sealed record PdfToken(int Start, int End, string Value, bool IsWord, bool IsName, bool IsNumber);

internal static class PdfTokenizer
{
    public static List<PdfToken> Tokenize(string source, out int inlineImageCount)
    {
        var tokens = new List<PdfToken>();
        inlineImageCount = 0;
        int i = 0;
        bool inInlineImageHeader = false;

        while (i < source.Length)
        {
            SkipWhiteAndComments(source, ref i);
            if (i >= source.Length) break;

            int start = i;
            char c = source[i];
            string value;
            bool isWord = false, isName = false, isNumber = false;

            if (c == '(')
            {
                i = ReadLiteralString(source, i);
                value = string.Empty;
            }
            else if (c == '<' && i + 1 < source.Length && source[i + 1] == '<')
            {
                i = ReadBalancedDictionary(source, i);
                value = string.Empty;
            }
            else if (c == '[')
            {
                i = ReadBalancedArray(source, i);
                value = string.Empty;
            }
            else if (c == '<')
            {
                i++;
                while (i < source.Length && source[i] != '>') i++;
                if (i < source.Length) i++;
                value = string.Empty;
            }
            else if (c == '/')
            {
                i++;
                while (i < source.Length && !IsDelimiterOrWhite(source[i])) i++;
                value = source.Substring(start, i - start);
                isName = true;
            }
            else
            {
                while (i < source.Length && !IsDelimiterOrWhite(source[i])) i++;
                if (i == start) { i++; continue; }
                value = source.Substring(start, i - start);
                isWord = true;
                isNumber = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
            }

            tokens.Add(new PdfToken(start, i, value, isWord, isName, isNumber));

            if (isWord && value == "BI")
                inInlineImageHeader = true;
            else if (isWord && value == "ID" && inInlineImageHeader)
            {
                inInlineImageHeader = false;
                int dataStart = i;
                int end = FindInlineImageEnd(source, dataStart);
                if (end > dataStart)
                {
                    tokens.Add(new PdfToken(dataStart, end, "<INLINE_IMAGE_DATA>", false, false, false));
                    inlineImageCount++;
                    i = end;
                }
            }
        }

        return tokens;
    }

    private static int FindInlineImageEnd(string source, int start)
    {
        // Inline image data ends at a whitespace-delimited EI token. The check is
        // intentionally conservative; if no boundary is found, the remainder is opaque.
        for (int i = start + 1; i + 2 < source.Length; i++)
        {
            if ((source[i] == ' ' || source[i] == '\r' || source[i] == '\n' || source[i] == '\t') &&
                source[i + 1] == 'E' && source[i + 2] == 'I' &&
                (i + 3 == source.Length || IsDelimiterOrWhite(source[i + 3])))
                return i + 3;
        }
        return source.Length;
    }

    private static int ReadLiteralString(string s, int start)
    {
        int depth = 1;
        int i = start + 1;
        while (i < s.Length && depth > 0)
        {
            char c = s[i++];
            if (c == '\\')
            {
                if (i < s.Length && s[i] == '\r') i++;
                if (i < s.Length && s[i] == '\n') i++;
                else if (i < s.Length) i++;
            }
            else if (c == '(') depth++;
            else if (c == ')') depth--;
        }
        return i;
    }

    private static int ReadBalancedArray(string s, int start)
    {
        int depth = 1;
        int i = start + 1;
        while (i < s.Length && depth > 0)
        {
            char c = s[i];
            if (c == '(') { i = ReadLiteralString(s, i); continue; }
            if (c == '<' && i + 1 < s.Length && s[i + 1] == '<') { i = ReadBalancedDictionary(s, i); continue; }
            if (c == '[') depth++;
            else if (c == ']') depth--;
            i++;
        }
        return i;
    }

    private static int ReadBalancedDictionary(string s, int start)
    {
        int depth = 1;
        int i = start + 2;
        while (i < s.Length && depth > 0)
        {
            char c = s[i];
            if (c == '(') { i = ReadLiteralString(s, i); continue; }
            if (c == '<' && i + 1 < s.Length && s[i + 1] == '<') { depth++; i += 2; continue; }
            if (c == '>' && i + 1 < s.Length && s[i + 1] == '>') { depth--; i += 2; continue; }
            i++;
        }
        return i;
    }

    private static void SkipWhiteAndComments(string s, ref int i)
    {
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i])) { i++; continue; }
            if (s[i] == '%')
            {
                while (i < s.Length && s[i] != '\r' && s[i] != '\n') i++;
                continue;
            }
            break;
        }
    }

    private static bool IsDelimiterOrWhite(char c) =>
        char.IsWhiteSpace(c) || c is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
}
