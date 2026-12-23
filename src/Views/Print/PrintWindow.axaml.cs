using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AnimeNotepad.Views.Print
{
    public sealed class PrinterInfo
    {
        public string Name { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string Status { get; init; } = "Lista";
        public string Details { get; init; } = "Impresora del sistema";
        public bool IsDefault { get; init; }
        public bool IsSystemDefaultFallback { get; init; }
        public bool IsPdfExport { get; init; }

        public override string ToString() => DisplayName;
    }

    public sealed class PrintOptionsResult
    {
        public string? PrinterName { get; init; }
        public bool IsPdfExport { get; init; }
        public bool PrintSelectionOnly { get; init; }
        public int Copies { get; init; } = 1;
        public bool Landscape { get; init; }
        public string PaperSize { get; init; } = "Letter";
        public double FontSizePt { get; init; } = 11;
        public bool IncludeHeader { get; init; } = true;
    }

    public partial class PrintWindow : Window
    {
        private readonly string _documentTitle;
        private readonly string _fullText;
        private readonly string _selectedText;
        private readonly bool _hasSelection;
        private readonly List<PrinterInfo> _printers = new();
        private bool _isUiReady;

        public PrintOptionsResult? Options { get; private set; }

        public PrintWindow() : this("Sin título", string.Empty, string.Empty)
        {
        }

        public PrintWindow(string documentTitle, string fullText, string selectedText)
        {
            InitializeComponent();
            _documentTitle = string.IsNullOrWhiteSpace(documentTitle) ? "Sin título" : documentTitle;
            _fullText = fullText ?? string.Empty;
            _selectedText = selectedText ?? string.Empty;
            _hasSelection = !string.IsNullOrEmpty(_selectedText);

            RangeSelectionRadio.IsEnabled = _hasSelection;
            if (!_hasSelection)
            {
                RangeAllRadio.IsChecked = true;
            }

            _isUiReady = true;
            UpdatePreviewAndSummary();
            _ = LoadPrintersAsync();
        }

        private async Task LoadPrintersAsync()
        {
            PrinterStatusText.Text = "Buscando impresoras...";
            PrinterDetailsText.Text = "-";
            _printers.Clear();

            var discovered = await Task.Run(DiscoverPrinters);
            _printers.AddRange(discovered);

            PrinterComboBox.ItemsSource = null;
            PrinterComboBox.ItemsSource = _printers;

            int defaultIdx = _printers.FindIndex(p => p.IsDefault);
            PrinterComboBox.SelectedIndex = defaultIdx >= 0 ? defaultIdx : 0;
            UpdateSelectedPrinterDetails();
            UpdatePreviewAndSummary();
        }

        private static List<PrinterInfo> DiscoverPrinters()
        {
            var list = new List<PrinterInfo>();

            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    string output = RunCommand(
                        "powershell",
                        "-NoProfile -Command \"Get-Printer | ForEach-Object { ($_.Name) + '|' + ($_.PrinterStatus) + '|' + ($_.Default) + '|' + ($_.Location) + '|' + ($_.DriverName) }\"");

                    foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var parts = rawLine.Split('|');
                        if (parts.Length < 3) continue;

                        string name = parts[0].Trim();
                        if (string.IsNullOrEmpty(name)) continue;

                        string rawStatus = parts[1].Trim();
                        bool isDefault = bool.TryParse(parts[2].Trim(), out bool d) && d;
                        string location = parts.Length > 3 ? parts[3].Trim() : string.Empty;
                        string driver = parts.Length > 4 ? parts[4].Trim() : string.Empty;

                        string status = rawStatus.ToLowerInvariant() switch
                        {
                            "normal" => "Lista",
                            "offline" => "Sin conexión",
                            "paused" => "Pausada",
                            "printing" => "Imprimiendo",
                            "error" => "Error",
                            "" => "Lista",
                            _ => rawStatus
                        };

                        string details = !string.IsNullOrEmpty(location) && !string.IsNullOrEmpty(driver)
                            ? $"{driver} ({location})"
                            : !string.IsNullOrEmpty(driver)
                                ? driver
                                : !string.IsNullOrEmpty(location)
                                    ? location
                                    : "Impresora de Windows";

                        list.Add(new PrinterInfo
                        {
                            Name = name,
                            DisplayName = isDefault ? $"{name} (Predeterminada)" : name,
                            Status = status,
                            Details = details,
                            IsDefault = isDefault
                        });
                    }
                }
                else
                {
                    string defaultPrinter = string.Empty;
                    string defOut = RunCommand("lpstat", "-d");
                    int colonIdx = defOut.IndexOf(':');
                    if (colonIdx >= 0)
                    {
                        defaultPrinter = defOut[(colonIdx + 1)..].Trim();
                    }

                    var queueNames = new List<string>();
                    string lpstatE = RunCommand("lpstat", "-e");
                    foreach (string rawLine in lpstatE.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string q = rawLine.Trim();
                        if (!string.IsNullOrEmpty(q) && !q.StartsWith("lpstat:", StringComparison.OrdinalIgnoreCase))
                        {
                            queueNames.Add(q);
                        }
                    }

                    if (queueNames.Count == 0)
                    {
                        string lpstatA = RunCommand("lpstat", "-a");
                        foreach (string rawLine in lpstatA.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (rawLine.StartsWith("lpstat:", StringComparison.OrdinalIgnoreCase)) continue;
                            var tokens = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (tokens.Length >= 2)
                            {
                                queueNames.Add(tokens[0].Trim());
                            }
                        }
                    }

                    foreach (string name in queueNames)
                    {
                        string detailOut = RunCommand("lpstat", $"-l -p \"{name}\"");
                        string lower = detailOut.ToLowerInvariant();
                        string status = lower.Contains("disabled") || lower.Contains("deshabilitada")
                            ? "Deshabilitada"
                            : lower.Contains("printing") || lower.Contains("imprimiendo")
                                ? "Imprimiendo"
                                : "Lista";

                        string description = ExtractField(detailOut, "Descripción:", "Description:");
                        string location = ExtractField(detailOut, "Ubicación:", "Location:");
                        string details = !string.IsNullOrEmpty(description) && !string.IsNullOrEmpty(location)
                            ? $"{description} — {location}"
                            : !string.IsNullOrEmpty(description)
                                ? description
                                : !string.IsNullOrEmpty(location)
                                    ? location
                                    : name;

                        bool isDefault = name.Equals(defaultPrinter, StringComparison.OrdinalIgnoreCase);
                        string friendlyLabel = !string.IsNullOrEmpty(description) ? description : name;

                        list.Add(new PrinterInfo
                        {
                            Name = name,
                            DisplayName = isDefault ? $"{friendlyLabel} (Predeterminada)" : friendlyLabel,
                            Status = status,
                            Details = details,
                            IsDefault = isDefault
                        });
                    }
                }
            }
            catch
            {
                // Fallback entries added below
            }

            if (list.Count == 0)
            {
                list.Add(new PrinterInfo
                {
                    Name = string.Empty,
                    DisplayName = "Impresora por defecto del sistema",
                    Status = "Sin impresoras detectadas (usará predeterminada)",
                    Details = "Cola predeterminada del sistema operativo",
                    IsDefault = true,
                    IsSystemDefaultFallback = true
                });
            }

            list.Add(new PrinterInfo
            {
                Name = "__PDF__",
                DisplayName = "Guardar como PDF (.pdf)",
                Status = "Disponible",
                Details = "Exportación directa a archivo PDF multipágina",
                IsDefault = false,
                IsPdfExport = true
            });

            return list;
        }

        private static string ExtractField(string text, params string[] prefixes)
        {
            foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                foreach (string prefix in prefixes)
                {
                    if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return trimmed[prefix.Length..].Trim();
                    }
                }
            }
            return string.Empty;
        }

        private static string RunCommand(string fileName, string arguments)
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.Start();
            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(3000))
            {
                try { process.Kill(); } catch { }
            }
            return output;
        }

        private void UpdateSelectedPrinterDetails()
        {
            if (PrinterComboBox.SelectedItem is PrinterInfo info)
            {
                PrinterStatusText.Text = info.Status;
                PrinterDetailsText.Text = info.Details;
                PrinterSystemText.Text = info.IsPdfExport
                    ? "Generador PDF integrado (AnimeNotepad)"
                    : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                        ? "macOS (CUPS / lpr)"
                        : RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                            ? "Windows Print Spooler"
                            : "Linux (CUPS / lpr)";

                CopiesUpDown.IsEnabled = !info.IsPdfExport;
                PrintButton.Content = info.IsPdfExport ? "Guardar PDF..." : "Imprimir";
            }
        }

        private double GetSelectedFontSizePt() => FontSizeComboBox.SelectedIndex switch
        {
            0 => 9,
            2 => 13,
            _ => 11
        };

        private void UpdatePreviewAndSummary()
        {
            if (!_isUiReady) return;

            bool printSelection = _hasSelection && RangeSelectionRadio.IsChecked == true;
            string activeText = printSelection ? _selectedText : _fullText;
            bool includeHeader = IncludeHeaderCheckBox.IsChecked == true;
            bool landscape = OrientationComboBox.SelectedIndex == 1;
            string paper = PaperComboBox.SelectedIndex == 1 ? "A4" : "Carta";
            double fontSizePt = GetSelectedFontSizePt();
            int copies = (int)(CopiesUpDown.Value ?? 1);
            bool isPdf = (PrinterComboBox.SelectedItem as PrinterInfo)?.IsPdfExport == true;

            var previewSb = new StringBuilder();
            if (includeHeader)
            {
                previewSb.AppendLine($"=== {_documentTitle} ===");
                previewSb.AppendLine();
            }
            previewSb.Append(string.IsNullOrEmpty(activeText) ? "(Documento vacío)" : activeText);
            PreviewTextBox.Text = previewSb.ToString();
            PreviewTextBox.FontSize = fontSizePt + 1;

            int estimatedPages = EstimatePageCount(activeText, paper, landscape, fontSizePt, includeHeader);
            string rangeDesc = printSelection
                ? $"Selección ({activeText.Length} car.)"
                : $"Documento completo ({activeText.Length} car.)";
            string copiesDesc = isPdf ? "1 archivo PDF" : copies == 1 ? "1 copia" : $"{copies} copias";
            string orientDesc = landscape ? "Horizontal" : "Vertical";
            string pagesDesc = estimatedPages == 1 ? "1 pág. aprox." : $"{estimatedPages} págs. aprox.";

            SummaryText.Text = $"{rangeDesc} • {pagesDesc} • {copiesDesc} • {orientDesc} • {paper} • {fontSizePt:0} pt";
            PrintButton.IsEnabled = !string.IsNullOrEmpty(activeText);
        }

        private static int EstimatePageCount(string text, string paper, bool landscape, double fontSizePt, bool includeHeader)
        {
            if (string.IsNullOrEmpty(text)) return 1;
            double pageW = paper == "A4" ? 595.28 : 612.0;
            double pageH = paper == "A4" ? 841.89 : 792.0;
            if (landscape) (pageW, pageH) = (pageH, pageW);

            const double margin = 48.0;
            int maxChars = Math.Max(20, (int)Math.Floor((pageW - margin * 2) / (fontSizePt * 0.56)));
            double lineHeight = fontSizePt * 1.38;
            double usableH = (pageH - margin * 2) - (includeHeader ? 44.0 : 0.0);
            int linesPerPage = Math.Max(1, (int)Math.Floor(usableH / lineHeight));

            int totalLines = 0;
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                totalLines += Math.Max(1, (int)Math.Ceiling(Math.Max(1, raw.Length) / (double)maxChars));
            }
            return Math.Max(1, (int)Math.Ceiling(totalLines / (double)linesPerPage));
        }

        private void PrinterComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            UpdateSelectedPrinterDetails();
            UpdatePreviewAndSummary();
        }

        private void OptionChanged(object? sender, RoutedEventArgs e) => UpdatePreviewAndSummary();

        private void OptionComboChanged(object? sender, SelectionChangedEventArgs e) => UpdatePreviewAndSummary();

        private void CopiesUpDown_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e) => UpdatePreviewAndSummary();

        private void RefreshPrinters_Click(object? sender, RoutedEventArgs e)
        {
            _ = LoadPrintersAsync();
        }

        private void Aceptar_Click(object? sender, RoutedEventArgs e)
        {
            var selectedPrinter = PrinterComboBox.SelectedItem as PrinterInfo;
            bool isPdf = selectedPrinter?.IsPdfExport == true;
            string? printerName = (selectedPrinter != null && !selectedPrinter.IsSystemDefaultFallback && !isPdf)
                ? selectedPrinter.Name
                : null;

            Options = new PrintOptionsResult
            {
                PrinterName = printerName,
                IsPdfExport = isPdf,
                PrintSelectionOnly = _hasSelection && RangeSelectionRadio.IsChecked == true,
                Copies = (int)(CopiesUpDown.Value ?? 1),
                Landscape = OrientationComboBox.SelectedIndex == 1,
                PaperSize = PaperComboBox.SelectedIndex == 1 ? "A4" : "Letter",
                FontSizePt = GetSelectedFontSizePt(),
                IncludeHeader = IncludeHeaderCheckBox.IsChecked == true
            };

            Close(true);
        }

        private void Cancelar_Click(object? sender, RoutedEventArgs e)
        {
            Options = null;
            Close(false);
        }
    }
}
