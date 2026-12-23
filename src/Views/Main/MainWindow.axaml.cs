using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Media;
using Avalonia.Layout;

using AnimeNotepad.Services;
using AnimeNotepad.Views.About;
using AnimeNotepad.Views.FontColor;
using AnimeNotepad.Views.Logs;
using AnimeNotepad.Views.Manual;
using AnimeNotepad.Views.Password;
using AnimeNotepad.Views.Print;
using AnimeNotepad.Views.Update;

namespace AnimeNotepad.Views.Main;

public partial class MainWindow : Window
{
    private string? _currentFilePath = null;
    private string? _currentPassword = null;
    private bool _isModified = false;
    private bool _isInitializing = true;
    private bool _hasCustomForeground;
    private double _zoomLevel = 14;

    public MainWindow() : this(null)
    {
    }

    public MainWindow(string? initialFilePath = null)
    {
        InitializeComponent();
        LoadEditorSettings();

        EditorTextBox.PropertyChanged += (s, e) =>
        {
            if (e.Property == TextBox.CaretIndexProperty)
            {
                UpdateCaretPosition();
            }
        };

        EditorTextBox.AddHandler(InputElement.KeyDownEvent, EditorTextBox_KeyDown, RoutingStrategies.Tunnel);

        UpdateTitleAndStatus();
        UpdateCaretPosition();
        RefreshRecentFilesMenu();
        _isInitializing = false;

        if (!string.IsNullOrEmpty(initialFilePath))
        {
            _ = OpenPathAsync(initialFilePath);
        }
    }

    private void EditorTextBox_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;

        if (!_isModified)
        {
            _isModified = true;
        }
        EditorTextBox.AddHandler(InputElement.KeyDownEvent, EditorTextBox_KeyDown, RoutingStrategies.Tunnel);

        UpdateTitleAndStatus();
    }

    private void UpdateTitleAndStatus()
    {
        string fileName = string.IsNullOrEmpty(_currentFilePath) ? "Sin título" : Path.GetFileName(_currentFilePath);
        string modMarker = _isModified ? "*" : "";
        this.Title = $"{modMarker}{fileName} - AnimeNotepad";

        var statusFileName = this.FindControl<TextBlock>("StatusFileName");
        if (statusFileName != null) statusFileName.Text = fileName;

        var statusDocState = this.FindControl<TextBlock>("StatusDocState");
        if (statusDocState != null) statusDocState.Text = _isModified ? "● Modificado" : "✓ Guardado";

        var statusLength = this.FindControl<TextBlock>("StatusLength");
        if (statusLength != null)
        {
            string text = EditorTextBox.Text ?? string.Empty;
            int lines = text.Length == 0 ? 1 : text.Split('\n').Length;
            int words = string.IsNullOrWhiteSpace(text)
                ? 0
                : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            statusLength.Text = $"Líneas: {lines} | Palabras: {words} | Caracteres: {text.Length}";
        }
    }

    private void UpdateCaretPosition()
    {
        var statusCursor = this.FindControl<TextBlock>("StatusCursorPosition");
        if (statusCursor == null) return;

        int caret = EditorTextBox.CaretIndex;
        string text = EditorTextBox.Text ?? string.Empty;
        caret = Math.Clamp(caret, 0, text.Length);

        int line = 1;
        int lastNewline = -1;
        for (int i = 0; i < caret; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lastNewline = i;
            }
        }
        int col = (caret - lastNewline);
        statusCursor.Text = $"Lín {line}, Col {col}";
    }

    private void EditorTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None) return;

        string text = EditorTextBox.Text ?? string.Empty;
        int caret = Math.Clamp(EditorTextBox.CaretIndex, 0, text.Length);

        if (e.Key == Key.Up)
        {
            bool isFirstLine = text.LastIndexOf('\n', Math.Max(0, caret - 1)) == -1 || caret == 0;
            if (isFirstLine && caret > 0)
            {
                EditorTextBox.CaretIndex = 0;
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Down)
        {
            bool isLastLine = caret >= text.Length || text.IndexOf('\n', caret) == -1;
            if (isLastLine && caret < text.Length)
            {
                EditorTextBox.CaretIndex = text.Length;
                e.Handled = true;
            }
        }
    }

    private void AddRecentFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        var settings = SettingsService.Load();
        settings.RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        settings.RecentFiles.Insert(0, path);
        if (settings.RecentFiles.Count > 10)
        {
            settings.RecentFiles.RemoveRange(10, settings.RecentFiles.Count - 10);
        }
        SettingsService.Save(settings);
        RefreshRecentFilesMenu();
    }

    private void RefreshRecentFilesMenu()
    {
        var recentMenu = this.FindControl<MenuItem>("RecentFilesMenu");
        if (recentMenu == null) return;

        recentMenu.Items.Clear();
        var settings = SettingsService.Load();

        if (settings.RecentFiles.Count == 0)
        {
            recentMenu.Items.Add(new MenuItem { Header = "(Vacío)", IsEnabled = false });
            return;
        }

        foreach (string path in settings.RecentFiles)
        {
            var item = new MenuItem
            {
                Header = Path.GetFileName(path)
            };
            ToolTip.SetTip(item, path);
            string capturedPath = path;
            item.Click += async (_, _) =>
            {
                if (!File.Exists(capturedPath))
                {
                    await ShowMessageAsync("Archivo no encontrado", $"El archivo ya no existe:\n{capturedPath}");
                    var current = SettingsService.Load();
                    current.RecentFiles.RemoveAll(p => string.Equals(p, capturedPath, StringComparison.OrdinalIgnoreCase));
                    SettingsService.Save(current);
                    RefreshRecentFilesMenu();
                    return;
                }
                if (await ConfirmProceedWithUnsavedChangesAsync())
                {
                    await OpenPathAsync(capturedPath);
                }
            };
            recentMenu.Items.Add(item);
        }

        recentMenu.Items.Add(new Separator());
        var clearItem = new MenuItem { Header = "Limpiar lista" };
        clearItem.Click += (_, _) =>
        {
            var current = SettingsService.Load();
            current.RecentFiles.Clear();
            SettingsService.Save(current);
            RefreshRecentFilesMenu();
        };
        recentMenu.Items.Add(clearItem);
    }

    private enum ConfirmChoice
    {
        Save,
        Discard,
        Cancel
    }

    private async Task<ConfirmChoice> PromptUnsavedChangesAsync()
    {
        if (!_isModified) return ConfirmChoice.Discard;

        string fileName = string.IsNullOrEmpty(_currentFilePath) ? "Sin título" : Path.GetFileName(_currentFilePath);
        return await ShowConfirmDialogAsync(
            "Guardar cambios",
            $"¿Deseas guardar los cambios efectuados en \"{fileName}\"?"
        );
    }

    private async void MenuNew_Click(object? sender, RoutedEventArgs e)
    {
        var choice = await PromptUnsavedChangesAsync();
        if (choice == ConfirmChoice.Cancel) return;

        if (choice == ConfirmChoice.Save)
        {
            bool saved = await SaveAsync();
            if (!saved) return;
        }

        _isInitializing = true;
        EditorTextBox.Text = string.Empty;
        _currentFilePath = null;
        _currentPassword = null;
        _isModified = false;
        _isInitializing = false;

        UpdateTitleAndStatus();
        UpdateCaretPosition();
    }

    private async void MenuOpen_Click(object? sender, RoutedEventArgs e)
    {
        var choice = await PromptUnsavedChangesAsync();
        if (choice == ConfirmChoice.Cancel) return;

        if (choice == ConfirmChoice.Save)
        {
            bool saved = await SaveAsync();
            if (!saved) return;
        }

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir archivo de texto",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Archivos AnimeNotepad (*.txt, *.uwu)") { Patterns = new[] { "*.txt", "*.uwu" } },
                new FilePickerFileType("Todos los archivos (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (files.Count >= 1) await OpenPathAsync(files[0].Path.LocalPath);
    }

    private async void MenuSave_Click(object? sender, RoutedEventArgs e)
    {
        await SaveAsync();
    }

    private async void MenuSaveAs_Click(object? sender, RoutedEventArgs e)
    {
        await SaveAsAsync();
    }

    private async Task<bool> SaveAsync()
    {
        if (string.IsNullOrEmpty(_currentFilePath))
        {
            return await SaveAsAsync();
        }

        try
        {
            if (IsUwuPath(_currentFilePath))
            {
                if (_currentPassword == null) return false;
                await File.WriteAllBytesAsync(_currentFilePath, UwuFileService.Encrypt(EditorTextBox.Text ?? string.Empty, _currentPassword));
            }
            else
            {
                await File.WriteAllTextAsync(_currentFilePath, EditorTextBox.Text ?? string.Empty, Encoding.UTF8);
            }
            _isModified = false;
            EditorTextBox.AddHandler(InputElement.KeyDownEvent, EditorTextBox_KeyDown, RoutingStrategies.Tunnel);

        UpdateTitleAndStatus();
            LogService.Info("Editor", "Documento guardado");
            return true;
        }
        catch (Exception ex)
        {
            LogService.Error("Editor", "Error al guardar el documento", ex);
            await ShowMessageAsync("Error al guardar", $"No se pudo guardar el archivo:\n{ex.Message}");
            return false;
        }
    }

    private async Task<bool> SaveAsAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return false;

        string suggested = string.IsNullOrEmpty(_currentFilePath) ? "Sin título.txt" : Path.GetFileName(_currentFilePath);

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar archivo como",
            SuggestedFileName = suggested,
            DefaultExtension = "txt",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("Documentos de texto (*.txt)") { Patterns = new[] { "*.txt" } },
                new FilePickerFileType("Archivo cifrado (*.uwu)") { Patterns = new[] { "*.uwu" } },
                new FilePickerFileType("Todos los archivos (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (file != null)
        {
            try
            {
                string path = file.Path.LocalPath;
                if (IsUwuPath(path))
                {
                    string? password = await AskPasswordAsync("Escribe una contraseña para proteger el archivo .uwu:");
                    if (password == null) return false;
                    await File.WriteAllBytesAsync(path, UwuFileService.Encrypt(EditorTextBox.Text ?? string.Empty, password));
                    _currentPassword = password;
                }
                else
                {
                    await File.WriteAllTextAsync(path, EditorTextBox.Text ?? string.Empty, Encoding.UTF8);
                    _currentPassword = null;
                }

                _currentFilePath = path;
                _isModified = false;
                EditorTextBox.AddHandler(InputElement.KeyDownEvent, EditorTextBox_KeyDown, RoutingStrategies.Tunnel);

        UpdateTitleAndStatus();
                LogService.Info("Editor", "Documento guardado");
                return true;
            }
            catch (Exception ex)
            {
                LogService.Error("Editor", "Error al guardar el documento", ex);
                await ShowMessageAsync("Error al guardar", $"No se pudo guardar el archivo:\n{ex.Message}");
            }
        }
        return false;
    }

    private async Task<bool> ConfirmProceedWithUnsavedChangesAsync()
    {
        var choice = await PromptUnsavedChangesAsync();
        if (choice == ConfirmChoice.Cancel) return false;
        if (choice == ConfirmChoice.Save) return await SaveAsync();
        return true;
    }

    public async Task OpenExternalFileAsync(string path)
    {
        if (!await ConfirmProceedWithUnsavedChangesAsync()) return;
        await OpenPathAsync(path);
    }

    private async Task OpenPathAsync(string path)
    {
        try
        {
            string content;
            if (IsUwuPath(path))
            {
                string? password = await AskPasswordAsync("Escribe la contraseña del archivo .uwu:");
                if (password == null) return;
                await using var encryptedStream = File.OpenRead(path);
                content = UwuFileService.Decrypt(encryptedStream, password);
                _currentPassword = password;
            }
            else
            {
                content = await File.ReadAllTextAsync(path, Encoding.UTF8);
                _currentPassword = null;
            }

            _isInitializing = true;
            EditorTextBox.Text = content;
            _currentFilePath = path;
            _isModified = false;
            _isInitializing = false;
            AddRecentFile(path);
            EditorTextBox.AddHandler(InputElement.KeyDownEvent, EditorTextBox_KeyDown, RoutingStrategies.Tunnel);

        UpdateTitleAndStatus();
            UpdateCaretPosition();
            LogService.Info("Editor", "Documento abierto");
        }
        catch (Exception ex)
        {
            LogService.Error("Editor", "Error al abrir un documento", ex);
            await ShowMessageAsync("Error al abrir", $"No se pudo abrir el archivo:\n{ex.Message}");
        }
    }

    private async Task<string?> AskPasswordAsync(string prompt)
    {
        var dialog = new PasswordWindow(prompt);
        var result = await dialog.ShowDialog<bool?>(this);
        return result == true ? dialog.Password : null;
    }

    private static bool IsUwuPath(string path) => string.Equals(Path.GetExtension(path), ".uwu", StringComparison.OrdinalIgnoreCase);

    private async void Window_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (!_isModified) return;

        e.Cancel = true;

        var choice = await PromptUnsavedChangesAsync();
        if (choice == ConfirmChoice.Cancel) return;

        if (choice == ConfirmChoice.Save)
        {
            bool saved = await SaveAsync();
            if (!saved) return;
        }

        _isModified = false;
        this.Close();
    }

    private async void MenuExit_Click(object? sender, RoutedEventArgs e)
    {
        var choice = await PromptUnsavedChangesAsync();
        if (choice == ConfirmChoice.Cancel) return;

        if (choice == ConfirmChoice.Save)
        {
            bool saved = await SaveAsync();
            if (!saved) return;
        }

        _isModified = false;
        this.Close();
    }

    private void MenuUndo_Click(object? sender, RoutedEventArgs e) => EditorTextBox.Undo();
    private void MenuRedo_Click(object? sender, RoutedEventArgs e) => EditorTextBox.Redo();
    private void MenuCut_Click(object? sender, RoutedEventArgs e) => EditorTextBox.Cut();
    private void MenuCopy_Click(object? sender, RoutedEventArgs e) => EditorTextBox.Copy();
    private void MenuPaste_Click(object? sender, RoutedEventArgs e) => EditorTextBox.Paste();
    private void MenuSelectAll_Click(object? sender, RoutedEventArgs e) => EditorTextBox.SelectAll();

    private async void MenuFonts_Click(object? sender, RoutedEventArgs e)
    {
        var fontWindow = new FontColorWindow(
            EditorTextBox.FontFamily,
            EditorTextBox.FontSize,
            EditorTextBox.FontWeight,
            EditorTextBox.FontStyle,
            null,
            _hasCustomForeground ? EditorTextBox.Foreground : null
        );
        fontWindow.SelectTab(0);

        var result = await fontWindow.ShowDialog<FontColorDialogResult>(this);
        if (result != null)
        {
            ApplyFontColorResult(result);
        }
    }

    private async void MenuColors_Click(object? sender, RoutedEventArgs e)
    {
        var fontWindow = new FontColorWindow(
            EditorTextBox.FontFamily,
            EditorTextBox.FontSize,
            EditorTextBox.FontWeight,
            EditorTextBox.FontStyle,
            null,
            _hasCustomForeground ? EditorTextBox.Foreground : null
        );
        fontWindow.SelectTab(1);

        var result = await fontWindow.ShowDialog<FontColorDialogResult>(this);
        if (result != null)
        {
            ApplyFontColorResult(result);
        }
    }

    private void ApplyFontColorResult(FontColorDialogResult result)
    {
        EditorTextBox.FontFamily = result.FontFamily ?? EditorTextBox.FontFamily;
        EditorTextBox.FontSize = result.FontSize;
        _zoomLevel = result.FontSize;
        EditorTextBox.FontWeight = result.FontWeight;
        EditorTextBox.FontStyle = result.FontStyle;

        if (result.ColorChanged && result.Foreground != null)
        {
            EditorTextBox.Foreground = result.Foreground;
            _hasCustomForeground = true;
        }
        else if (!result.ColorChanged)
        {
            EditorTextBox.ClearValue(TextBox.ForegroundProperty);
            _hasCustomForeground = false;
        }

        SaveEditorSettings();
    }

    private void MenuZoomIn_Click(object? sender, RoutedEventArgs e)
    {
        _zoomLevel = EditorTextBox.FontSize;
        if (_zoomLevel < 72)
        {
            _zoomLevel += 2;
            EditorTextBox.FontSize = _zoomLevel;
            SaveEditorSettings();
        }
    }

    private void MenuZoomOut_Click(object? sender, RoutedEventArgs e)
    {
        _zoomLevel = EditorTextBox.FontSize;
        if (_zoomLevel > 8)
        {
            _zoomLevel -= 2;
            EditorTextBox.FontSize = _zoomLevel;
            SaveEditorSettings();
        }
    }

    private void MenuZoomReset_Click(object? sender, RoutedEventArgs e)
    {
        _zoomLevel = 14;
        EditorTextBox.FontSize = _zoomLevel;
        SaveEditorSettings();
    }

    private void LoadEditorSettings()
    {
        EditorSettings settings = SettingsService.Load();
        if (!string.IsNullOrWhiteSpace(settings.FontFamily))
            EditorTextBox.FontFamily = new FontFamily(settings.FontFamily);

        EditorTextBox.FontSize = double.IsFinite(settings.FontSize) ? Math.Clamp(settings.FontSize, 8, 72) : 14;
        EditorTextBox.FontWeight = settings.IsBold ? FontWeight.Bold : FontWeight.Normal;
        EditorTextBox.FontStyle = settings.IsItalic ? FontStyle.Italic : FontStyle.Normal;
        if (!string.IsNullOrWhiteSpace(settings.Foreground))
        {
            try
            {
                EditorTextBox.Foreground = new SolidColorBrush(Color.Parse(settings.Foreground));
                _hasCustomForeground = true;
            }
            catch (FormatException ex)
            {
                LogService.Warn("SettingsService", "El color guardado no es válido", ex);
            }
        }
        _zoomLevel = EditorTextBox.FontSize;
    }

    private void SaveEditorSettings()
    {
        string? color = _hasCustomForeground && EditorTextBox.Foreground is ISolidColorBrush brush
            ? brush.Color.ToString()
            : null;
        var settings = SettingsService.Load();
        settings.FontFamily = EditorTextBox.FontFamily?.Name;
        settings.FontSize = EditorTextBox.FontSize;
        settings.IsBold = EditorTextBox.FontWeight == FontWeight.Bold;
        settings.IsItalic = EditorTextBox.FontStyle == FontStyle.Italic;
        settings.Foreground = color;
        SettingsService.Save(settings);
    }

    private async void MenuPrint_Click(object? sender, RoutedEventArgs e)
    {
        string fullText = EditorTextBox.Text ?? string.Empty;
        string selectedText = EditorTextBox.SelectedText ?? string.Empty;
        string docTitle = string.IsNullOrEmpty(_currentFilePath) ? "Sin título" : Path.GetFileName(_currentFilePath);

        var printWindow = new PrintWindow(docTitle, fullText, selectedText);
        var result = await printWindow.ShowDialog<bool>(this);

        if (!result || printWindow.Options is not { } opts) return;

        string textToPrint = opts.PrintSelectionOnly ? selectedText : fullText;

        if (opts.IsPdfExport)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            string suggestedName = Path.GetFileNameWithoutExtension(docTitle);
            if (string.IsNullOrWhiteSpace(suggestedName)) suggestedName = "Documento";

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Guardar impresión como PDF",
                SuggestedFileName = $"{suggestedName}.pdf",
                DefaultExtension = "pdf",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("Documento PDF (*.pdf)") { Patterns = new[] { "*.pdf" } }
                }
            });

            if (file == null) return;

            try
            {
                PdfPrintService.SaveTextAsPdf(
                    file.Path.LocalPath,
                    textToPrint,
                    docTitle,
                    opts.PaperSize,
                    opts.Landscape,
                    opts.FontSizePt,
                    opts.IncludeHeader);

                await ShowMessageAsync("PDF guardado", $"El documento PDF se guardó correctamente en:\n{file.Path.LocalPath}");
            }
            catch (Exception ex)
            {
                LogService.Error("Print", "Error al exportar a PDF", ex);
                await ShowMessageAsync("Error de PDF", $"No se pudo generar el PDF:\n{ex.Message}");
            }
            return;
        }

        string tempFile = Path.Combine(Path.GetTempPath(), $"AnimeNotepad_Print_{Guid.NewGuid():N}.txt");
        try
        {
            string payload = opts.IncludeHeader
                ? $"=== {docTitle} ===\n\n{textToPrint}"
                : textToPrint;
            await File.WriteAllTextAsync(tempFile, payload, new UTF8Encoding(false));

            if (System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows))
            {
                await PrintOnWindowsAsync(tempFile, docTitle, textToPrint, opts);
                await ShowMessageAsync("Impresión", "Documento enviado a la impresora de Windows.");
            }
            else
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "lpr",
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                if (!string.IsNullOrEmpty(opts.PrinterName))
                {
                    psi.ArgumentList.Add("-P");
                    psi.ArgumentList.Add(opts.PrinterName);
                }
                if (opts.Copies > 1)
                {
                    psi.ArgumentList.Add($"-#{opts.Copies}");
                }
                psi.ArgumentList.Add("-T");
                psi.ArgumentList.Add(docTitle);
                psi.ArgumentList.Add("-o");
                psi.ArgumentList.Add($"media={opts.PaperSize}");
                if (opts.Landscape)
                {
                    psi.ArgumentList.Add("-o");
                    psi.ArgumentList.Add("landscape");
                }
                int cpi = opts.FontSizePt <= 9 ? 14 : opts.FontSizePt >= 13 ? 10 : 12;
                psi.ArgumentList.Add("-o");
                psi.ArgumentList.Add($"cpi={cpi}");
                psi.ArgumentList.Add(tempFile);

                using var process = System.Diagnostics.Process.Start(psi)
                    ?? throw new InvalidOperationException("No se pudo iniciar el comando lpr.");
                string stderr = await process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();

                if (process.ExitCode != 0)
                {
                    string details = string.IsNullOrWhiteSpace(stderr)
                        ? $"Código de salida {process.ExitCode}"
                        : stderr.Trim();
                    throw new InvalidOperationException($"El sistema de impresión devolvió un error:\n{details}");
                }

                string osName = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX)
                    ? "macOS"
                    : "Linux";
                await ShowMessageAsync("Impresión", $"Documento enviado correctamente a la impresora de {osName}.");
            }
        }
        catch (Exception ex)
        {
            LogService.Error("Print", "Error al imprimir documento", ex);
            await ShowMessageAsync("Error de Impresión", $"No se pudo completar la impresión:\n{ex.Message}");
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
        }
    }

    private static async Task PrintOnWindowsAsync(string tempFile, string docTitle, string bodyText, PrintOptionsResult opts)
    {
        await File.WriteAllTextAsync(tempFile, bodyText, Encoding.UTF8);

        string printerEsc = (opts.PrinterName ?? string.Empty).Replace("'", "''");
        string titleEsc = docTitle.Replace("'", "''");
        string fileEsc = tempFile.Replace("'", "''");
        string paperTarget = opts.PaperSize.Equals("A4", StringComparison.OrdinalIgnoreCase) ? "A4" : "Letter";
        string landscapeStr = opts.Landscape ? "$true" : "$false";
        string headerStr = opts.IncludeHeader ? "$true" : "$false";
        string fontSizeStr = opts.FontSizePt.ToString(System.Globalization.CultureInfo.InvariantCulture);

        string psScript = $@"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$text = Get-Content -LiteralPath '{fileEsc}' -Raw -Encoding UTF8
if ($null -eq $text) {{ $text = '' }}
$lines = $text -split ""`r?`n""
$doc = New-Object System.Drawing.Printing.PrintDocument
$doc.DocumentName = '{titleEsc}'
if ('{printerEsc}' -ne '') {{ $doc.PrinterSettings.PrinterName = '{printerEsc}' }}
$doc.PrinterSettings.Copies = {opts.Copies}
$doc.DefaultPageSettings.Landscape = {landscapeStr}
foreach ($ps in $doc.PrinterSettings.PaperSizes) {{
    if ($ps.Kind.ToString() -eq '{paperTarget}') {{
        $doc.DefaultPageSettings.PaperSize = $ps
        break
    }}
}}
$font = New-Object System.Drawing.Font('Consolas', {fontSizeStr})
$headerFont = New-Object System.Drawing.Font('Segoe UI', 9)
$script:idx = 0
$script:pageNum = 0
$doc.add_PrintPage({{
    param($sender, $e)
    $script:pageNum++
    $bounds = $e.MarginBounds
    $y = [float]$bounds.Top
    $lineHeight = $font.GetHeight($e.Graphics)
    if ({headerStr}) {{
        $e.Graphics.DrawString('{titleEsc}', $headerFont, [System.Drawing.Brushes]::Gray, $bounds.Left, $y)
        $pTxt = 'Página ' + $script:pageNum
        $pSize = $e.Graphics.MeasureString($pTxt, $headerFont)
        $e.Graphics.DrawString($pTxt, $headerFont, [System.Drawing.Brushes]::Gray, ($bounds.Right - $pSize.Width), $y)
        $y += $headerFont.GetHeight($e.Graphics) + 8
    }}
    $fmt = New-Object System.Drawing.StringFormat
    while ($script:idx -lt $lines.Length) {{
        $line = $lines[$script:idx]
        if ($line -eq '') {{ $line = ' ' }}
        $layoutSize = New-Object System.Drawing.SizeF($bounds.Width, ($bounds.Bottom - $y))
        $charsFitted = 0
        $linesFilled = 0
        $measured = $e.Graphics.MeasureString($line, $font, $layoutSize, $fmt, [ref]$charsFitted, [ref]$linesFilled)
        if (($y + $measured.Height) -gt $bounds.Bottom -and $y -gt ($bounds.Top + 30)) {{
            $e.HasMorePages = $true
            return
        }}
        $rect = New-Object System.Drawing.RectangleF($bounds.Left, $y, $bounds.Width, ($bounds.Bottom - $y))
        $e.Graphics.DrawString($line, $font, [System.Drawing.Brushes]::Black, $rect, $fmt)
        $y += [Math]::Max($lineHeight, $measured.Height)
        $script:idx++
    }}
    $e.HasMorePages = $false
}})
$doc.Print()
";

        string encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "powershell",
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-EncodedCommand");
        psi.ArgumentList.Add(encodedCommand);

        using var process = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException("No se pudo iniciar PowerShell para imprimir.");
        string stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            string details = string.IsNullOrWhiteSpace(stderr)
                ? $"Código de salida {process.ExitCode}"
                : stderr.Trim();
            throw new InvalidOperationException(details);
        }
    }

    private async void MenuManual_Click(object? sender, RoutedEventArgs e)
    {
        var manualWindow = new ManualWindow();
        await manualWindow.ShowDialog(this);
    }

    private async void MenuAbout_Click(object? sender, RoutedEventArgs e)
    {
        var aboutWindow = new AboutWindow();
        await aboutWindow.ShowDialog(this);
    }

    private async void MenuLogs_Click(object? sender, RoutedEventArgs e)
    {
        var logsWindow = new LogsWindow();
        await logsWindow.ShowDialog(this);
    }

    private async void MenuCheckUpdates_Click(object? sender, RoutedEventArgs e)
    {
        var updateWindow = new UpdateWindow();
        await updateWindow.ShowDialog(this);
    }

    private Task ShowMessageAsync(string title, string message)
    {
        var tcs = new TaskCompletionSource();
        var msgBox = new Window
        {
            Title = title,
            Width = 360,
            MinHeight = 160,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var root = new Grid
        {
            Margin = new Thickness(20),
            RowDefinitions = new RowDefinitions("*,Auto")
        };

        var textBlock = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(textBlock, 0);

        var btnOk = new Button
        {
            Content = "Aceptar",
            HorizontalAlignment = HorizontalAlignment.Right,
            Width = 90,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        btnOk.Click += (_, _) => msgBox.Close();
        Grid.SetRow(btnOk, 1);

        root.Children.Add(textBlock);
        root.Children.Add(btnOk);
        msgBox.Content = root;

        msgBox.Closed += (_, _) => tcs.TrySetResult();
        return msgBox.ShowDialog(this);
    }

    private async Task<ConfirmChoice> ShowConfirmDialogAsync(string title, string message)
    {
        var choice = ConfirmChoice.Cancel;
        var dialog = new Window
        {
            Title = title,
            Width = 420,
            MinHeight = 160,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var root = new Grid
        {
            Margin = new Thickness(20),
            RowDefinitions = new RowDefinitions("*,Auto")
        };

        var textBlock = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20),
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 14
        };
        Grid.SetRow(textBlock, 0);

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 10
        };

        var btnSave = new Button
        {
            Content = "Guardar",
            Width = 90,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        btnSave.Click += (_, _) =>
        {
            choice = ConfirmChoice.Save;
            dialog.Close();
        };

        var btnDiscard = new Button
        {
            Content = "No guardar",
            Width = 90,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        btnDiscard.Click += (_, _) =>
        {
            choice = ConfirmChoice.Discard;
            dialog.Close();
        };

        var btnCancel = new Button
        {
            Content = "Cancelar",
            Width = 90,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        btnCancel.Click += (_, _) =>
        {
            choice = ConfirmChoice.Cancel;
            dialog.Close();
        };

        buttonPanel.Children.Add(btnSave);
        buttonPanel.Children.Add(btnDiscard);
        buttonPanel.Children.Add(btnCancel);
        Grid.SetRow(buttonPanel, 1);

        root.Children.Add(textBlock);
        root.Children.Add(buttonPanel);
        dialog.Content = root;

        await dialog.ShowDialog(this);
        return choice;
    }
}