using System.Globalization;
using System.Text.RegularExpressions;

namespace asset_tool.Mcp;

public static partial class SpineTools
{
    private const string OriginalFolder = "원본";

    /// <summary>What spine_render_batch does with every scene. LargestAmong is set only for pick='largest'.</summary>
    private sealed record SceneBatchOptions(
        string OutputDir, SpineSettings Settings, Regex SkeletonPattern, string Animation, double Time, double SampleFps,
        bool Crop, int Padding, bool IncludeSkins, Regex? LargestAmong);

    /// <summary>One scene folder of spine_render_batch: renders its skeletons and keeps what to report.</summary>
    private sealed class SceneBatch
    {
        private readonly SceneBatchOptions _options;
        private readonly string _name;
        private readonly string _outDir;
        private readonly List<string> _skeletons;
        private readonly List<string> _missingAnimation = [], _noParts = [], _empty = [], _skinVariants = [], _chosen = [], _warnings = [];

        public List<string> Rendered { get; } = [];
        public string? Error { get; private set; }

        private SceneBatch(string sceneDir, SceneBatchOptions options)
        {
            _options = options;
            _name = Path.GetFileName(sceneDir);
            _outDir = Path.Combine(options.OutputDir, _name);
            _skeletons = Directory.EnumerateFiles(Path.Combine(sceneDir, OriginalFolder), "*.skel")
                                  .Where(f => options.SkeletonPattern.IsMatch(Path.GetFileNameWithoutExtension(f)))
                                  .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>A scene that fails keeps its error and what it rendered so far; the other scenes go on.</summary>
        public static SceneBatch Render(string sceneDir, SceneBatchOptions options, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scene = new SceneBatch(sceneDir, options);
            try
            {
                int index = 0;
                foreach (var (partsDir, files) in scene.PlanProjects())
                    scene.RenderProject(partsDir, files, index++, cancellationToken);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { scene.Error = ex.Message; }
            return scene;
        }

        /// <summary>
        /// Skeletons sharing a parts folder go into one editor project. A project holds all its skeletons at once, so memory
        /// grows with their number (skin variants included): keep each to about MaxSkeletonsPerProject.
        /// </summary>
        private List<(string PartsDir, List<string> Files)> PlanProjects()
        {
            var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var skel in _skeletons)
            {
                var parts = SpineRenderer.GuessPartsDir(skel);
                if (parts is null) { _noParts.Add(Path.GetFileNameWithoutExtension(skel)); continue; }
                if (!groups.TryGetValue(parts, out var list)) groups[parts] = list = [];
                list.Add(skel);
            }

            var projects = new List<(string, List<string>)>();
            foreach (var (partsDir, files) in groups)
            {
                var current = new List<string>();
                int cost = 0;
                foreach (var file in files)
                {
                    int fileCost = 1 + (_options.IncludeSkins ? SkelSkinReader.TryRead(file)?.ExtraSkins.Count ?? 0 : 0);
                    if (current.Count > 0 && cost + fileCost > MaxSkeletonsPerProject)
                    {
                        projects.Add((partsDir, current));
                        current = [];
                        cost = 0;
                    }
                    current.Add(file);
                    cost += fileCost;
                }
                if (current.Count > 0) projects.Add((partsDir, current));
            }
            return projects;
        }

        private void RenderProject(string partsDir, List<string> files, int index, CancellationToken cancellationToken)
        {
            var work = Path.Combine(_options.OutputDir, WorkFolder, _name, $"g{index}");
            var project = SpineRenderer.PrepareMany(files, partsDir, work, _options.Settings, _options.IncludeSkins, cancellationToken);
            var names = project.Skeletons;
            _skinVariants.AddRange(names.Where(n => n.Contains("__")));
            var framesDir = Path.Combine(work, FramesFolder);
            // Without a crop every PNG needs the same scene-wide canvas; with it, tight per-frame bounds are far cheaper to export.
            var frames = SpineRenderer.ExportAllSkeletons(project, names, framesDir, _options.SampleFps, maxBounds: !_options.Crop, scalePercent: 100, cancellationToken);

            Directory.CreateDirectory(_outDir);
            var largest = _options.LargestAmong is { } among ? PickLargestFrames(names, frames, among) : null;
            foreach (var name in names)
            {
                var frame = largest is null ? FrameAtTime(name, frames) : largest.GetValueOrDefault(name);
                if (frame is null) { _missingAnimation.Add(name); continue; }
                if (largest is not null)
                    _chosen.Add(string.Create(CultureInfo.InvariantCulture, $"{name} = {frame.Animation}@{frame.Index / _options.SampleFps:0.00}"));
                bool saved = SaveFrame(frame.Path, Path.Combine(_outDir, name + ".png"), _options.Crop, _options.Padding);
                (saved ? Rendered : _empty).Add(name);
            }
            _warnings.AddRange(project.Warnings.Where(w => !w.Contains("dimensions changed", StringComparison.OrdinalIgnoreCase)));
            Directory.Delete(framesDir, recursive: true); // full-canvas frames are large and not needed any more
        }

        private SpineFrame? FrameAtTime(string skeleton, IReadOnlyList<SpineFrame> frames)
        {
            var own = frames.Where(f => f.Skeleton == skeleton && f.Animation == _options.Animation).OrderBy(f => f.Index).ToList();
            if (own.Count == 0) return null;
            int index = Math.Clamp((int)Math.Round(_options.Time * _options.SampleFps), 0, own[^1].Index);
            return own.First(f => f.Index == index);
        }

        /// <summary>
        /// A skeleton that now only has skin variants may still have a plain file from an earlier run (typically just its shadow).
        /// Those are reported, never deleted.
        /// </summary>
        private List<string> FindStalePlainFiles() =>
            _skinVariants.Select(v => v[..v.IndexOf("__", StringComparison.Ordinal)]).Distinct()
                         .Where(b => !Rendered.Contains(b) && File.Exists(Path.Combine(_outDir, b + ".png")))
                         .ToList();

        public object Report() => new
        {
            scene = _name,
            matched = _skeletons.Count,
            renderedCount = Rendered.Count,
            rendered = Rendered,
            missingAnimation = _missingAnimation,
            noPartsFolder = _noParts,
            emptyImage = _empty,
            skinVariants = _skinVariants,
            chosenFrames = _chosen,
            stalePlainFiles = FindStalePlainFiles(),
            warnings = _warnings.Distinct().Take(10),
            error = Error
        };
    }
}
