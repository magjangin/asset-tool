using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace asset_tool
{
    public partial class MainWindow : Window
    {
        private const int ThumbnailSize = 96;

        private RgbaImage? _sourceImage;
        private string? _sourceFileName;
        private List<AtlasPage>? _atlasPages;
        private CancellationTokenSource? _batchCts;
        private bool _busy;
        private bool _closed;
        private readonly StringBuilder _log = new();

        public ObservableCollection<PartItem> Parts { get; private set; } = new();

        public MainWindow()
        {
            InitializeComponent();
            PartsList.ItemsSource = Parts;
            UpdateActionButtons();
            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, OnDragOver);
            AddHandler(DragDrop.DropEvent, OnDrop);
            Closing += (_, _) => CancelBatch();
            Closed += (_, _) =>
            {
                _closed = true;
                CancelBatch();
                ClearParts();
                var oldPreview = PreviewImage.Source as IDisposable;
                PreviewImage.Source = null;
                oldPreview?.Dispose();
            };
        }

        // ---------------------------------------------------------------- state

        private void SetBusy(bool busy, bool batch = false)
        {
            _busy = busy;
            OpenButton.IsEnabled = !busy;
            AtlasOpenButton.IsEnabled = !busy;
            BatchButton.IsEnabled = !busy;
            CancelBatchButton.IsEnabled = busy && batch;
            UpdateActionButtons();
        }

        private void UpdateActionButtons()
        {
            SplitButton.IsEnabled = !_busy && _sourceImage != null;
            bool atlasReady = _sourceImage != null && _atlasPages is { Count: > 0 };
            AtlasSplitButton.IsEnabled = !_busy && atlasReady;

            // 지금 누를 차례인 버튼 하나만 강조한다: 열기 → 분리 → 내보내기.
            bool split = Parts.Count > 0;
            AtlasOpenButton.Classes.Set("accent", _sourceImage is null);
            AtlasSplitButton.Classes.Set("accent", atlasReady && !split);
            SplitButton.Classes.Set("accent", _sourceImage != null && !atlasReady && !split);
            ExportButton.Classes.Set("accent", split);
            PartsGuideText.Text = _sourceImage is null
                ? "먼저 왼쪽 1번에서 파일을 여세요."
                : atlasReady
                    ? "왼쪽 2번의 '아틀라스로 분리'를 누르세요."
                    : "왼쪽 2번의 '자동 감지로 분리'를 누르거나 아틀라스를 여세요.";
            UpdateSelectionCount();
        }

        private void OnSelectAllClick(object? sender, RoutedEventArgs e) => SetAllIncluded(true);

        private void OnDeselectAllClick(object? sender, RoutedEventArgs e) => SetAllIncluded(false);

        private void SetAllIncluded(bool included)
        {
            foreach (var part in Parts)
                part.Include = included;
            UpdateSelectionCount();
        }

        private void UpdateSelectionCount()
        {
            int selected = Parts.Count(p => p.Include);
            SelectionCountText.Text = Parts.Count == 0 ? "" : $"{selected} / {Parts.Count} 선택됨";
            ExportButton.IsEnabled = !_busy && selected > 0;
            SelectAllButton.IsEnabled = DeselectAllButton.IsEnabled = Parts.Count > 0;
            PartsGuide.IsVisible = Parts.Count == 0;
        }

        private void OnPartPropertyChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(PartItem.Include))
                UpdateSelectionCount();
        }

        private void ShowError(string what, Exception ex)
        {
            if (_closed) return;
            StatusText.Text = $"{what}: {ex.Message}";
        }

        private ExtractOptions BuildExtractOptions() => new()
        {
            RemoveOverlapLeaks = OverlapCheckBox.IsChecked == true,
            ColorCutout = CutoutCheckBox.IsChecked == true,
            RemoveSmallIslands = IslandCheckBox.IsChecked == true,
            Tolerance = (int)(CutoutToleranceBox.Value ?? 100),
            RestoreOriginalSize = RestoreOrigCheckBox.IsChecked == true
        };

        private NamingMode SelectedNamingMode => NamingComboBox.SelectedIndex switch
        {
            1 => NamingMode.Flatten,
            2 => NamingMode.LeafOnly,
            _ => NamingMode.KeepFolders
        };

        // ---------------------------------------------------------------- parts list

        // Built off the UI thread: the PNG is encoded once and reused for export.
        private sealed record PreparedPart(string Name, int X, int Y, int Width, int Height,
                                           byte[] Png, Bitmap Thumbnail, string Note);

        private static PreparedPart Prepare(string name, int x, int y, RgbaImage image, string note)
        {
            var png = image.EncodePng();
            return new PreparedPart(name, x, y, image.Width, image.Height, png,
                                    CreateThumbnail(png, image.Width, image.Height), note);
        }

        private static Bitmap CreateThumbnail(byte[] png, int width, int height)
        {
            using var stream = new MemoryStream(png);
            if (width <= ThumbnailSize && height <= ThumbnailSize)
                return new Bitmap(stream);
            return width >= height
                ? Bitmap.DecodeToWidth(stream, ThumbnailSize)
                : Bitmap.DecodeToHeight(stream, ThumbnailSize);
        }

        private void ReplaceParts(IEnumerable<PreparedPart> prepared)
        {
            ClearParts(updateCount: false);
            var next = new ObservableCollection<PartItem>();
            foreach (var p in prepared)
            {
                var item = new PartItem
                {
                    Name = p.Name,
                    Thumbnail = p.Thumbnail,
                    X = p.X,
                    Y = p.Y,
                    Width = p.Width,
                    Height = p.Height,
                    PngData = p.Png,
                    Note = p.Note
                };
                item.PropertyChanged += OnPartPropertyChanged;
                next.Add(item);
            }
            Parts = next;
            PartsList.ItemsSource = next;
            UpdateSelectionCount();
        }

        private void ClearParts(bool updateCount = true)
        {
            var old = Parts.ToList();
            var empty = new ObservableCollection<PartItem>();
            Parts = empty;
            PartsList.ItemsSource = empty;
            foreach (var part in old)
            {
                part.PropertyChanged -= OnPartPropertyChanged;
                part.Dispose();
            }
            if (updateCount) UpdateSelectionCount();
        }

        // ---------------------------------------------------------------- single file

        private async void OnOpenClick(object? sender, RoutedEventArgs e)
        {
            if (_busy) return;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "PNG 열기",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("PNG 이미지") { Patterns = new[] { "*.png" } }
                    }
                });

                if (files.Count == 0) return;

                byte[] bytes;
                await using (var stream = await files[0].OpenReadAsync())
                using (var ms = new MemoryStream())
                {
                    await stream.CopyToAsync(ms);
                    bytes = ms.ToArray();
                }

                await LoadSourceAsync(bytes, files[0].Name);
                if (!_closed) StatusText.Text = string.Empty;
            }
            catch (Exception ex)
            {
                ShowError("PNG를 열지 못했습니다", ex);
            }
        }

        private async Task LoadSourceAsync(byte[] bytes, string fileName, bool manageBusy = true)
        {
            if (manageBusy) SetBusy(true);
            Bitmap? preview = null;
            try
            {
                var (image, decodedPreview) = await Task.Run(() =>
                {
                    var decoded = RgbaImage.Decode(bytes);
                    using var ms = new MemoryStream(bytes);
                    return (decoded, new Bitmap(ms));
                });
                preview = decodedPreview;
                if (_closed)
                {
                    preview.Dispose();
                    preview = null;
                    return;
                }

                var oldPreview = PreviewImage.Source as IDisposable;
                PreviewImage.Source = preview;
                preview = null;
                oldPreview?.Dispose();

                _sourceImage = image;
                _sourceFileName = fileName;
                FilePathText.Text = fileName;
                ClearParts();
                LeftTabs.SelectedIndex = 0;
            }
            finally
            {
                preview?.Dispose();
                if (manageBusy && !_closed) SetBusy(false);
            }
        }

        private static string? DroppedPath(DragEventArgs e) =>
            e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(IsSupportedDrop);

        private static bool IsSupportedDrop(string? path) =>
            path != null && (Directory.Exists(path) || IsAtlas(path) || IsPng(path));

        private static bool IsPng(string path) => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

        private static bool IsAtlas(string path) =>
            path.EndsWith(".atlas", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".atlas.txt", StringComparison.OrdinalIgnoreCase);

        private void OnDragOver(object? sender, DragEventArgs e) =>
            e.DragEffects = _busy || DroppedPath(e) is null ? DragDropEffects.None : DragDropEffects.Copy;

        private async void OnDrop(object? sender, DragEventArgs e)
        {
            if (_busy || DroppedPath(e) is not { } path) return;
            try
            {
                if (Directory.Exists(path))
                {
                    ModeTabs.SelectedItem = BatchTab;
                    await RunBatchAsync(path);
                    return;
                }

                ModeTabs.SelectedIndex = 0;
                if (IsAtlas(path))
                {
                    await OpenAtlasAsync(path);
                    return;
                }
                await LoadSourceAsync(await File.ReadAllBytesAsync(path), Path.GetFileName(path));
                if (!_closed) StatusText.Text = string.Empty;
            }
            catch (Exception ex)
            {
                ShowError("파일을 열지 못했습니다", ex);
            }
        }

        private static AtlasPage? FindPage(List<AtlasPage> pages, string? pngFileName) =>
            pngFileName is null
                ? null
                : pages.FirstOrDefault(p => string.Equals(Path.GetFileName(p.ImageFile), pngFileName, StringComparison.OrdinalIgnoreCase));

        private async void OnAtlasOpenClick(object? sender, RoutedEventArgs e)
        {
            if (_busy) return;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "아틀라스 열기",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Spine Atlas") { Patterns = new[] { "*.atlas", "*.atlas.txt" } }
                    }
                });

                if (files.Count == 0) return;

                var file = files[0];
                var localPath = file.TryGetLocalPath();
                if (localPath is null)
                {
                    StatusText.Text = "아틀라스 파일 경로를 읽을 수 없습니다.";
                    return;
                }

                await OpenAtlasAsync(localPath);
            }
            catch (Exception ex)
            {
                ShowError("아틀라스를 읽지 못했습니다", ex);
            }
        }

        private async Task OpenAtlasAsync(string localPath)
        {
            if (_busy) return;
            SetBusy(true);
            try
            {
                var pages = await Task.Run(() => AtlasParser.Parse(localPath));
                if (_closed) return;
                _atlasPages = pages;
                AtlasPathText.Text = Path.GetFileName(localPath);

                int regionCount = pages.Sum(p => p.Regions.Count);
                var message = new StringBuilder($"아틀라스 로드됨: 페이지 {pages.Count}개, 리전 {regionCount}개");
                if (pages.Count > 1)
                {
                    var pageNames = string.Join(", ", pages.Select(p => $"{Path.GetFileName(p.ImageFile)}({p.Regions.Count})"));
                    message.Append($" - 페이지별 리전 수: {pageNames}. 여기서는 열린 PNG에 맞는 페이지만 분리하고, '폴더 일괄 처리'는 모든 페이지를 한 번에 처리합니다.");
                }

                // Asset rippers put the texture in a sibling folder (TextAsset\ vs
                // Texture2D\), so find and open the page PNG automatically unless
                // the PNG already open belongs to this atlas.
                if (pages.Count > 0 && FindPage(pages, _sourceFileName) is null)
                {
                    var pngPath = await Task.Run(() => PagePngLocator.FindNear(localPath, pages[0].ImageFile));
                    if (_closed) return;
                    if (pngPath != null)
                    {
                        var bytes = await File.ReadAllBytesAsync(pngPath);
                        if (_closed) return;
                        await LoadSourceAsync(bytes, Path.GetFileName(pngPath), manageBusy: false);
                        message.Append($" · 페이지 PNG를 자동으로 열었습니다: {pngPath}");
                    }
                    else
                    {
                        message.Append($" · 페이지 PNG({pages[0].ImageFile})를 근처 폴더에서 찾지 못했습니다. 'PNG 열기'로 직접 열어 주세요.");
                    }
                }

                if (_closed) return;
                StatusText.Text = message.ToString();
            }
            catch (Exception ex)
            {
                ShowError("아틀라스를 읽지 못했습니다", ex);
            }
            finally
            {
                if (!_closed) SetBusy(false);
            }
        }

        private async void OnSplitClick(object? sender, RoutedEventArgs e)
        {
            if (_busy || _sourceImage is null) return;

            var source = _sourceImage;
            SetBusy(true);
            try
            {
                var prepared = await Task.Run(() =>
                {
                    var items = new List<PreparedPart>();
                    try
                    {
                        int i = 0;
                        foreach (var p in PartSplitter.Split(source))
                            items.Add(Prepare($"part_{++i:D2}", p.X, p.Y, p.Image, ""));
                        return items;
                    }
                    catch
                    {
                        foreach (var item in items) item.Thumbnail.Dispose();
                        throw;
                    }
                });

                if (_closed)
                {
                    foreach (var p in prepared) p.Thumbnail.Dispose();
                    return;
                }

                ReplaceParts(prepared);
                StatusText.Text = $"{Parts.Count}개 파츠 감지됨";
            }
            catch (Exception ex)
            {
                ShowError("자동 감지 중 오류", ex);
            }
            finally
            {
                if (!_closed) SetBusy(false);
            }
        }

        private async void OnAtlasSplitClick(object? sender, RoutedEventArgs e)
        {
            if (_busy || _sourceImage is null || _atlasPages is null) return;

            // Prefer the page whose declared image file name matches the loaded PNG;
            // fall back to the first one otherwise.
            var matchedPage = FindPage(_atlasPages, _sourceFileName);
            var page = matchedPage ?? _atlasPages.FirstOrDefault();
            if (page is null || page.Regions.Count == 0)
            {
                StatusText.Text = "아틀라스에서 사용할 리전을 찾지 못했습니다.";
                return;
            }

            var source = _sourceImage;
            var options = BuildExtractOptions();
            SetBusy(true);
            try
            {
                var (extraction, prepared) = await Task.Run(() =>
                {
                    var result = AtlasExtractor.ExtractPage(source, page, options);
                    var items = new List<PreparedPart>(result.Parts.Count);
                    try
                    {
                        foreach (var p in result.Parts)
                            items.Add(Prepare(p.Region.ExportName, p.Region.X, p.Region.Y, p.Image, DescribeCleanup(p)));
                        return (result, items);
                    }
                    catch
                    {
                        foreach (var item in items) item.Thumbnail.Dispose();
                        throw;
                    }
                });

                if (_closed)
                {
                    foreach (var p in prepared) p.Thumbnail.Dispose();
                    return;
                }

                ReplaceParts(prepared);
                StatusText.Text = DescribeExtraction(extraction, options, page, source, matchedPage != null);
            }
            catch (Exception ex)
            {
                ShowError("아틀라스 분리 중 오류", ex);
            }
            finally
            {
                if (!_closed) SetBusy(false);
            }
        }

        private static string DescribeCleanup(ExtractedPart part)
        {
            var notes = new List<string>();
            if (part.OverlapPixelsRemoved > 0) notes.Add($"겹친 옆 파츠 {part.OverlapPixelsRemoved}px 제거");
            if (part.ColorPixelsRemoved > 0) notes.Add($"색 누끼 {part.ColorPixelsRemoved}px 제거");
            return string.Join(", ", notes);
        }

        private string DescribeExtraction(PageExtraction extraction, ExtractOptions options, AtlasPage page,
                                          RgbaImage source, bool pageMatched)
        {
            var sb = new StringBuilder($"아틀라스 기준 {extraction.Parts.Count}개 파츠 생성");

            if (options.RemoveOverlapLeaks)
            {
                int cleaned = extraction.Parts.Count(p => p.OverlapPixelsRemoved > 0);
                if (!extraction.PageHasOverlaps)
                    sb.Append(" · 겹치는 리전 없음 (원본 그대로 잘라냄)");
                else if (cleaned > 0)
                    sb.Append($" · 리전 사각형이 겹치는 아틀라스: {cleaned}개 리전에서 끼어든 옆 파츠 조각 제거");
                else
                    sb.Append(" · 리전 사각형이 겹치지만 끼어든 조각은 없음");
            }

            if (extraction.SkippedRegions.Count > 0)
                sb.Append($" · 범위를 벗어나 제외됨: {string.Join(", ", extraction.SkippedRegions)}");

            var duplicates = extraction.Parts
                                       .GroupBy(p => p.Region.ExportName, StringComparer.OrdinalIgnoreCase)
                                       .Where(g => g.Count() > 1)
                                       .Select(g => g.Key)
                                       .ToList();
            if (duplicates.Count > 0)
                sb.Append($" · 이름 중복(내보내기 시 자동으로 구분됨): {string.Join(", ", duplicates)}");

            if (page.Width > 0 && page.Height > 0 && (page.Width != source.Width || page.Height != source.Height))
                sb.Append($" · 경고: 아틀라스의 페이지 크기({page.Width}x{page.Height})와 PNG 크기({source.Width}x{source.Height})가 다릅니다");

            if (!pageMatched && _atlasPages != null)
            {
                var pageList = string.Join(", ", _atlasPages.Select(p => Path.GetFileName(p.ImageFile)));
                sb.Append($" · 파일명이 일치하는 페이지를 찾지 못해 첫 페이지 사용 (아틀라스 페이지 목록: {pageList})");
            }

            return sb.ToString();
        }

        private async void OnExportClick(object? sender, RoutedEventArgs e)
        {
            if (_busy) return;
            try
            {
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "내보낼 폴더 선택",
                    AllowMultiple = false
                });

                if (folders.Count == 0) return;

                var folderPath = folders[0].TryGetLocalPath();
                if (folderPath is null)
                {
                    StatusText.Text = "선택한 폴더의 경로를 읽을 수 없습니다.";
                    return;
                }

                var namer = new ExportNamer(SelectedNamingMode);
                var jobs = Parts.Where(p => p.Include)
                                .Select((p, i) => (Path: Path.Combine(folderPath, namer.Next(p.Name, $"part_{i + 1:D2}") + ".png"), Data: p.PngData))
                                .ToList();

                SetBusy(true);
                try
                {
                    int overwritten = await Task.Run(() =>
                    {
                        int count = 0;
                        foreach (var (path, data) in jobs)
                        {
                            if (File.Exists(path)) count++;
                            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                            File.WriteAllBytes(path, data);
                        }
                        return count;
                    });

                    if (_closed) return;
                    var overwriteNote = overwritten > 0 ? $" (기존 파일 {overwritten}개를 덮어씀)" : "";
                    StatusText.Text = $"{jobs.Count}개 파일을 저장했습니다: {folderPath}{overwriteNote}";
                }
                finally
                {
                    if (!_closed) SetBusy(false);
                }
            }
            catch (Exception ex)
            {
                ShowError("내보내기 중 오류", ex);
            }
        }

        // ---------------------------------------------------------------- batch

        private async void OnBatchClick(object? sender, RoutedEventArgs e)
        {
            if (_busy) return;
            try
            {
                var inputs = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "일괄 처리할 폴더 선택 (.atlas와 PNG가 들어 있는 상위 폴더)",
                    AllowMultiple = false
                });
                if (inputs.Count == 0) return;

                var inputPath = inputs[0].TryGetLocalPath();
                if (inputPath is null)
                {
                    StatusText.Text = "입력 폴더의 경로를 읽을 수 없습니다.";
                    return;
                }

                await RunBatchAsync(inputPath);
            }
            catch (Exception ex)
            {
                ShowError("일괄 처리 중 오류", ex);
            }
        }

        private async Task RunBatchAsync(string inputPath)
        {
            try
            {
                var outputs = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "결과를 저장할 폴더 선택 (입력 폴더와 다른 곳)",
                    AllowMultiple = false,
                    SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(inputPath)
                });
                if (outputs.Count == 0) return;

                var outputPath = outputs[0].TryGetLocalPath();
                if (outputPath is null)
                {
                    StatusText.Text = "출력 폴더의 경로를 읽을 수 없습니다.";
                    return;
                }

                var options = new BatchOptions
                {
                    Extract = BuildExtractOptions(),
                    Naming = SelectedNamingMode,
                    CopyUnusedPngs = CopyUnusedCheckBox.IsChecked == true
                };

                _log.Clear();
                LogBox.Text = string.Empty;
                LeftTabs.SelectedItem = LogTab;
                BatchProgressBar.Value = 0;
                BatchProgressText.Text = string.Empty;
                StatusText.Text = "일괄 처리 중...";

                var cts = new CancellationTokenSource();
                _batchCts = cts;
                var progress = new BatchProgressBuffer();
                void ShowProgress()
                {
                    if (_closed) return;
                    var (p, newLines) = progress.Take();
                    if (p.Total > 0)
                    {
                        BatchProgressBar.Maximum = p.Total;
                        BatchProgressBar.Value = p.Done;
                        BatchProgressText.Text = $"{p.Done} / {p.Total}";
                    }
                    if (newLines.Length == 0) return;
                    _log.Append(newLines);
                    if (_log.Length > FinishedLogChars * 2)
                    {
                        var trimAt = _log.Length - FinishedLogChars;
                        for (int i = trimAt; i < _log.Length; i++)
                        {
                            if (_log[i] == '\n')
                            {
                                trimAt = i + 1;
                                break;
                            }
                        }
                        _log.Remove(0, Math.Min(trimAt, _log.Length));
                    }
                    ShowLog(LiveLogChars);
                }
                var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => ShowProgress());

                SetBusy(true, batch: true);
                timer.Start();
                try
                {
                    BatchSummary summary;
                    try
                    {
                        summary = await Task.Run(() => BatchProcessor.Run(inputPath, outputPath, options, progress, cts.Token), cts.Token);
                    }
                    finally
                    {
                        timer.Stop();
                        ShowProgress();
                        if (!_closed) ShowLog(FinishedLogChars);
                    }
                    if (_closed) return;
                    StatusText.Text = $"일괄 처리 완료: 아틀라스 {summary.Atlases}개 → 파츠 {summary.Parts}개 저장 " +
                                      $"(겹침 정리 {summary.CleanedRegions}개 리전, 복사한 PNG {summary.CopiedPngs}개, " +
                                      $"경고 {summary.Warnings}개, 실패 {summary.Failures}개). 로그 파일: {summary.LogPath}";
                }
                catch (OperationCanceledException) when (cts.IsCancellationRequested)
                {
                    if (!_closed)
                    {
                        _log.AppendLine("— 취소됨 —");
                        ShowLog(FinishedLogChars);
                        StatusText.Text = "일괄 처리를 취소했습니다. 이미 저장된 파일은 그대로 남아 있습니다.";
                    }
                }
                finally
                {
                    _batchCts = null;
                    cts.Dispose();
                    if (!_closed) SetBusy(false);
                }
            }
            catch (Exception ex)
            {
                ShowError("일괄 처리 중 오류", ex);
            }
        }

        private void OnCancelBatchClick(object? sender, RoutedEventArgs e) => CancelBatch();

        private void CancelBatch()
        {
            try { _batchCts?.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        // TextBox는 글자가 바뀔 때마다 전체를 다시 배치한다. 처리하는 동안에는 끝부분만, 끝나면 넉넉히 보여 준다.
        private const int LiveLogChars = 20_000;
        private const int FinishedLogChars = 300_000;

        private void ShowLog(int maxChars)
        {
            var start = Math.Max(0, _log.Length - maxChars);
            var text = _log.ToString(start, _log.Length - start);
            if (start > 0)
                text = $"… 앞부분 생략 (전체 내용은 끝난 뒤 출력 폴더의 {BatchProcessor.LogFileName}) …{Environment.NewLine}" +
                       text[(text.IndexOf('\n') + 1)..];
            LogBox.Text = text;
            LogBox.CaretIndex = text.Length;
        }

        // 일괄 처리는 한 줄마다 진행 상황을 보낸다. 줄마다 화면을 고치면 창이 멈추므로 모아 두고 화면이 주기적으로 가져간다.
        private sealed class BatchProgressBuffer : IProgress<BatchProgress>
        {
            private readonly object _gate = new();
            private readonly StringBuilder _newLines = new();
            private BatchProgress _latest;

            public void Report(BatchProgress value)
            {
                lock (_gate)
                {
                    _latest = value;
                    if (value.LogLine != null) _newLines.AppendLine(value.LogLine);
                }
            }

            public (BatchProgress Latest, string NewLines) Take()
            {
                lock (_gate)
                {
                    var lines = _newLines.ToString();
                    _newLines.Clear();
                    return (_latest, lines);
                }
            }
        }
    }
}
