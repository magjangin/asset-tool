using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;

namespace asset_tool.Mcp;

public static partial class SpineTools
{
    [McpServerTool(Name = "spine_render_batch", Destructive = false, Idempotent = true)]
    [Description("Render one frame (default: standby at 0.0 s) of many Spine 3.8 skeletons at once to transparent-background PNGs, cropped to what is painted. " +
                 "Built for the Muse Dash scene monsters: point rootDir at the folder holding the 장면NN folders (or at one 장면NN folder), choose scenes ('1-10,12') " +
                 "and a skeleton name regex (default: notes 05-08 and 10-17, each as _air and _road, e.g. 0113_air = blue, 0113_road = pink). " +
                 "Skeletons sharing a parts folder (the scene's sNN_atlas) are imported into one editor project, so a scene takes about 2-3 minutes instead of 1 minute per skeleton. " +
                 "Output: <outputDir>\\<scene folder>\\<skeleton>.png. Skeletons without the animation, or without a parts folder, are listed, not rendered.")]
    public static async Task<object> SpineRenderBatch(
        [Description("Folder containing the 장면NN folders (each with 원본 and 파츠), or a single 장면NN folder.")] string rootDir,
        [Description("Folder for the PNGs (<scene>\\<skeleton>.png) and the editor projects (_spine\\).")] string outputDir,
        [Description("Scene numbers to do: 'all' (default) or e.g. '1-10,12'. Matches the number at the end of the scene folder name.")] string scenes = "all",
        [Description("Regex on the skeleton file name without extension. Default '^\\d{2}(0[5-8]|1[0-7])_(air|road)$'.")] string skeletonPattern = @"^\d{2}(0[5-8]|1[0-7])_(air|road)$",
        [Description("Animation to take the frame from. Default 'standby'.")] string animation = "standby",
        [Description("Time in seconds inside the animation. Default 0 (first frame).")] double time = 0,
        [Description("Skeleton scale on import. Default 0.5 (see spine_contact_sheet).")] double importScale = 0.5,
        [Description("Crop each PNG to its painted area. Default true. When false every PNG has the scene-wide canvas.")] bool cropToContent = true,
        [Description("Transparent pixels kept around the crop. Default 2.")] int padding = 2,
        [Description("Sampling rate used when time is above 0 or pick is 'largest'. Default 10.")] double fps = 10,
        [Description("'time' (default): the frame at 'time' of 'animation'. 'largest': for every skeleton the sampled frame with the most painted pixels among the " +
                     "candidateAnimations (else among the last frames of all animations except out_*), reported in chosenFrames. Use it when the standby loop starts squashed " +
                     "(e.g. notes 06-08) or a note has no standby (e.g. 15) or the character is hidden at time 0.")] string pick = "time",
        [Description("Regex on animation names considered by pick='largest'. Default '^(stand|standby\\d*)$'.")] string candidateAnimations = @"^(stand|standby\d*)$",
        [Description("'all' (default): a skeleton with skins besides 'default' is rendered once per skin as <skeleton>__<skin>.png " +
                     "(Muse Dash keeps some body parts only in skins such as origin/xiemei/Miku/RinLen; without this a note like 0914 shows only its shadow). " +
                     "The plain <skeleton>.png is written only when its default skin is complete. 'default': skeletons as they are, skins untouched.")] string skins = "all",
        [Description("Path to Spine.com. Defaults to the SPINE_CLI environment variable, then C:\\Program Files\\Spine\\Spine.com.")] string? spineCliPath = null,
        [Description("Spine editor version to run (-u). Default 3.8.99.")] string spineVersion = "3.8.99",
        CancellationToken cancellationToken = default)
    {
        try
        {
            bool includeSkins;
            switch (skins.Trim().ToLowerInvariant())
            {
                case "all": includeSkins = true; break;
                case "default": includeSkins = false; break;
                default: return new { ok = false, error = "skins는 all 또는 default여야 합니다." };
            }
            bool pickLargest;
            switch (pick.Trim().ToLowerInvariant())
            {
                case "time": pickLargest = false; break;
                case "largest": pickLargest = true; break;
                default: return new { ok = false, error = "pick은 time 또는 largest여야 합니다." };
            }
            Regex candidatePattern;
            try { candidatePattern = new Regex(candidateAnimations, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)); }
            catch (ArgumentException ex) { return new { ok = false, error = $"candidateAnimations 정규식 오류: {ex.Message}" }; }
            if (!Directory.Exists(rootDir))
                return new { ok = false, error = $"폴더가 없습니다: {rootDir}" };
            if (time < 0 || fps <= 0 || importScale <= 0 || padding < 0)
                return new { ok = false, error = "time, fps, importScale, padding 값이 올바르지 않습니다." };
            Regex pattern;
            try { pattern = new Regex(skeletonPattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)); }
            catch (ArgumentException ex) { return new { ok = false, error = $"skeletonPattern 정규식 오류: {ex.Message}" }; }
            var wanted = ParseSceneNumbers(scenes, out var scenesError);
            if (scenesError is not null) return new { ok = false, error = scenesError };

            var sceneDirs = Directory.Exists(Path.Combine(rootDir, "원본"))
                ? new List<string> { Path.GetFullPath(rootDir) }
                : Directory.EnumerateDirectories(rootDir).Where(d => Directory.Exists(Path.Combine(d, "원본")))
                           .OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList();
            sceneDirs = sceneDirs.Where(d => wanted is null || (TrailingNumber(Path.GetFileName(d)) is { } n && wanted.Contains(n))).ToList();
            if (sceneDirs.Count == 0)
                return new { ok = false, error = "해당하는 장면 폴더가 없습니다 (<장면 폴더>\\원본 구조여야 합니다)." };

            var settings = new SpineSettings { CliPath = spineCliPath, Version = spineVersion, ImportScale = importScale };
            // Frame 0 is all that is needed at time 0, so sample coarsely and keep the export small.
            double sampleFps = time == 0 && !pickLargest ? 1 : fps;

            return await Task.Run<object>(() =>
            {
                var sceneResults = new List<object>();
                int total = 0;
                bool allOk = true;
                foreach (var sceneDir in sceneDirs)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var sceneName = Path.GetFileName(sceneDir);
                    var skels = Directory.EnumerateFiles(Path.Combine(sceneDir, "원본"), "*.skel")
                                         .Where(f => pattern.IsMatch(Path.GetFileNameWithoutExtension(f)))
                                         .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                    var rendered = new List<string>();
                    var missingAnimation = new List<string>();
                    var noParts = new List<string>();
                    var empty = new List<string>();
                    var skinVariants = new List<string>();
                    var chosen = new List<string>();
                    var warnings = new List<string>();
                    string? error = null;

                    try
                    {
                        var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                        foreach (var skel in skels)
                        {
                            var parts = SpineRenderer.GuessPartsDir(skel);
                            if (parts is null) { noParts.Add(Path.GetFileNameWithoutExtension(skel)); continue; }
                            if (!groups.TryGetValue(parts, out var list)) groups[parts] = list = new List<string>();
                            list.Add(skel);
                        }

                        // One editor project holds all its skeletons at once, so memory grows with their number
                        // (skin variants included): keep each project to about MaxSkeletonsPerProject.
                        var chunks = new List<(string PartsDir, List<string> Files)>();
                        foreach (var (partsDir, files) in groups)
                        {
                            var current = new List<string>();
                            int cost = 0;
                            foreach (var file in files)
                            {
                                int fileCost = 1 + (includeSkins ? SkelSkinReader.TryRead(file)?.ExtraSkins.Count ?? 0 : 0);
                                if (current.Count > 0 && cost + fileCost > MaxSkeletonsPerProject)
                                {
                                    chunks.Add((partsDir, current));
                                    current = new List<string>();
                                    cost = 0;
                                }
                                current.Add(file);
                                cost += fileCost;
                            }
                            if (current.Count > 0) chunks.Add((partsDir, current));
                        }

                        int groupIndex = 0;
                        foreach (var (partsDir, files) in chunks)
                        {
                            var work = Path.Combine(outputDir, WorkFolder, sceneName, $"g{groupIndex++}");
                            var project = SpineRenderer.PrepareMany(files, partsDir, work, settings, includeSkins, cancellationToken);
                            var names = project.Skeletons;
                            skinVariants.AddRange(names.Where(n => n.Contains("__")));
                            var framesDir = Path.Combine(work, FramesFolder);
                            // Without a crop every PNG needs the same scene-wide canvas; with it, tight per-frame bounds are far cheaper to export.
                            var frames = SpineRenderer.ExportAllSkeletons(project, names, framesDir, sampleFps, maxBounds: !cropToContent, scalePercent: 100, cancellationToken);

                            var outDir = Path.Combine(outputDir, sceneName);
                            Directory.CreateDirectory(outDir);
                            var picked = pickLargest
                                ? PickLargestFrames(names, frames, candidatePattern)
                                : new Dictionary<string, SpineFrame>();

                            foreach (var name in names)
                            {
                                string source;
                                if (pickLargest)
                                {
                                    if (!picked.TryGetValue(name, out var best)) { missingAnimation.Add(name); continue; }
                                    source = best.Path;
                                    chosen.Add(string.Create(CultureInfo.InvariantCulture, $"{name} = {best.Animation}@{best.Index / sampleFps:0.00}"));
                                }
                                else
                                {
                                    var own = frames.Where(f => f.Skeleton == name && f.Animation == animation).OrderBy(f => f.Index).ToList();
                                    if (own.Count == 0) { missingAnimation.Add(name); continue; }
                                    int index = Math.Clamp((int)Math.Round(time * sampleFps), 0, own[^1].Index);
                                    source = own.First(f => f.Index == index).Path;
                                }
                                var dest = Path.Combine(outDir, name + ".png");
                                if (!SaveFrame(source, dest, cropToContent, padding)) { empty.Add(name); continue; }
                                rendered.Add(name);
                            }
                            warnings.AddRange(project.Warnings.Where(w => !w.Contains("dimensions changed", StringComparison.OrdinalIgnoreCase)));
                            Directory.Delete(framesDir, recursive: true); // full-canvas frames are large and not needed any more
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { error = ex.Message; allOk = false; }

                    // A skeleton that now only has skin variants may still have a plain file from an earlier run
                    // (typically just its shadow). Report those, never delete them.
                    var stale = skinVariants.Select(v => v[..v.IndexOf("__", StringComparison.Ordinal)]).Distinct()
                                            .Where(b => !rendered.Contains(b) && File.Exists(Path.Combine(outputDir, sceneName, b + ".png")))
                                            .ToList();

                    total += rendered.Count;
                    sceneResults.Add(new
                    {
                        scene = sceneName,
                        matched = skels.Count,
                        renderedCount = rendered.Count,
                        rendered,
                        missingAnimation,
                        noPartsFolder = noParts,
                        emptyImage = empty,
                        skinVariants,
                        chosenFrames = chosen,
                        stalePlainFiles = stale,
                        warnings = warnings.Distinct().Take(10),
                        error
                    });
                }
                return new { ok = allOk, animation, time, importScale, totalRendered = total, outputDir = Path.GetFullPath(outputDir), scenes = sceneResults };
            }, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new { ok = false, error = "취소되었습니다. 일부 파일이 이미 출력됐을 수 있습니다." };
        }
        catch (Exception ex)
        {
            return new { ok = false, error = ex.Message };
        }
    }

    // pick='largest'. The frame with the most painted pixels among the candidate animations; with none, among the last
    // frame of every animation except out_* (a mid-way frame of an in_* animation can still be falling in on a long string).
    // The _air and _road versions of a note (and the same skin) share one animation and time, otherwise their poses differ:
    // the two skeletons have the same animation names with different lengths, so each alone would pick another moment.
    private static Dictionary<string, SpineFrame> PickLargestFrames(IReadOnlyList<string> names, IReadOnlyList<SpineFrame> frames, Regex candidatePattern)
    {
        var masses = new Dictionary<string, long>();
        long Mass(SpineFrame f) => masses.TryGetValue(f.Path, out var m) ? m : masses[f.Path] = PaintedMass(f.Path);

        // Sampled frames of a candidate animation are matched by animation and frame number; the "last frame of each
        // animation" fallback by animation name alone, since the pair's animations differ in length.
        (List<SpineFrame> Frames, bool LastFrames) Candidates(string name)
        {
            var mine = frames.Where(f => f.Skeleton == name).ToList();
            var found = mine.Where(f => candidatePattern.IsMatch(f.Animation)).ToList();
            if (found.Count > 0) return (found, false);
            return (mine.Where(f => !f.Animation.StartsWith("out", StringComparison.OrdinalIgnoreCase))
                        .GroupBy(f => f.Animation).Select(g => g.MaxBy(f => f.Index)!).ToList(), true);
        }
        static string Key(SpineFrame f, bool lastFrames) => lastFrames ? f.Animation : $"{f.Animation}@{f.Index}";

        var result = new Dictionary<string, SpineFrame>();
        // "0108_air" and "0108_road" -> "0108_*"; "0916_air__origin" -> "0916_*__origin"
        foreach (var pair in names.GroupBy(n => Regex.Replace(n, "_(air|road)", "_*", RegexOptions.CultureInvariant)))
        {
            var members = pair.ToDictionary(n => n, Candidates);
            if (members.Values.Any(c => c.Frames.Count == 0)) continue;

            var shared = members.Values.Select(c => c.Frames.Select(f => Key(f, c.LastFrames)).ToHashSet())
                                .Aggregate((a, b) => { a.IntersectWith(b); return a; });
            if (members.Count > 1 && shared.Count > 0)
            {
                var best = shared.OrderByDescending(k => members.Values.Sum(c => Mass(c.Frames.First(f => Key(f, c.LastFrames) == k))))
                                 .ThenBy(k => k, StringComparer.Ordinal).First();
                foreach (var (name, c) in members)
                    result[name] = c.Frames.First(f => Key(f, c.LastFrames) == best);
            }
            else
            {
                foreach (var (name, c) in members)
                    result[name] = c.Frames.OrderByDescending(Mass).ThenBy(f => f.Animation, StringComparer.Ordinal).ThenBy(f => f.Index).First();
            }
        }
        return result;
    }

    // Number of clearly visible pixels (alpha > 24): how much of the character is on screen in this frame.
    private static long PaintedMass(string path)
    {
        var px = RgbaImage.Load(path).Pixels;
        long n = 0;
        for (int i = 3; i < px.Length; i += 4)
            if (px[i] > 24) n++;
        return n;
    }

    // Writes the frame as a PNG, cropped to the painted area plus padding. False if nothing is painted.
    private static bool SaveFrame(string source, string dest, bool crop, int padding)
    {
        if (!crop) { File.Copy(source, dest, overwrite: true); return true; }
        var image = RgbaImage.Load(source);
        if (ContentBounds(image) is not { } b) return false;
        int x = Math.Max(0, b.Left - padding), y = Math.Max(0, b.Top - padding);
        int right = Math.Min(image.Width, b.Right + padding), bottom = Math.Min(image.Height, b.Bottom + padding);
        File.WriteAllBytes(dest, image.Crop(x, y, right - x, bottom - y).EncodePng());
        return true;
    }

    // Bounding box of what is painted (alpha > 4), except a flat blob far below or above the rest: a hovering
    // monster's ground shadow sits hundreds of pixels away and would shrink the monster to a speck in the file.
    // A shadow right under the monster stays.
    private static (int Left, int Top, int Right, int Bottom)? ContentBounds(RgbaImage image)
    {
        const int threshold = 4;
        int w = image.Width, h = image.Height;
        var px = image.Pixels;
        var rowCount = new int[h];
        for (int y = 0; y < h; y++)
        {
            int n = 0;
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > threshold) n++;
            rowCount[y] = n;
        }

        // Runs of consecutive painted rows.
        var runs = new List<(int Start, int End, long Mass)>();
        int start = -1;
        long mass = 0;
        for (int y = 0; y <= h; y++)
        {
            bool painted = y < h && rowCount[y] > 0;
            if (painted) { if (start < 0) start = y; mass += rowCount[y]; }
            else if (start >= 0) { runs.Add((start, y - 1, mass)); start = -1; mass = 0; }
        }
        if (runs.Count == 0) return null;

        var main = runs.MaxBy(r => r.Mass);
        int mainHeight = main.End - main.Start + 1;
        int minGap = Math.Max(12, mainHeight * 15 / 100);
        var kept = runs.Where(r =>
        {
            if (r == main) return true;
            int gap = r.End < main.Start ? main.Start - r.End - 1 : r.Start - main.End - 1;
            int height = r.End - r.Start + 1;
            int width = 0;
            for (int y = r.Start; y <= r.End; y++) width = Math.Max(width, rowCount[y]);
            bool flat = height * 5 <= width * 2; // wider than 2.5 x its height: an ellipse, not a limb
            return !(flat && gap > minGap);
        }).ToList();

        int top = kept.Min(r => r.Start), bottom = kept.Max(r => r.End);
        int left = w, rightEdge = -1;
        for (int y = top; y <= bottom; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > threshold) { if (x < left) left = x; if (x > rightEdge) rightEdge = x; }
        return (left, top, rightEdge + 1, bottom + 1);
    }

    private static int? TrailingNumber(string name)
    {
        var m = Regex.Match(name, @"(\d+)$", RegexOptions.CultureInvariant);
        return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    // "all" -> null (no filter); "1-10,12" -> {1..10, 12}
    private static HashSet<int>? ParseSceneNumbers(string spec, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(spec) || spec.Trim().Equals("all", StringComparison.OrdinalIgnoreCase)) return null;
        var set = new HashSet<int>();
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = Regex.Match(part, @"^(\d+)(?:-(\d+))?$", RegexOptions.CultureInvariant);
            if (!m.Success) { error = $"scenes 형식이 올바르지 않습니다: '{part}'. 예: 1-10,12"; return null; }
            int a = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : a;
            for (int n = Math.Min(a, b); n <= Math.Max(a, b); n++) set.Add(n);
        }
        return set;
    }
}
