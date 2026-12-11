using System.Text;
using SteamDatabase.ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.IO;
using ValveResourceFormat.ResourceTypes;

var vpkPath = @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\citadel\pak01_dir.vpk";
var outRoot = @"d:\Mods\DeadlockMods\CyclopsBebop\blender_workspace";
var rawDir = Path.Combine(outRoot, "raw_game_files");
Directory.CreateDirectory(rawDir);

using var pkg = new Package();
pkg.Read(vpkPath);

// 1. Export bebop.glb (mesh + skeleton) for Blender!
Console.WriteLine("=== [1/3] Exporting bebop.glb for Blender ===");
var mdlEntry = pkg.FindEntry("models/heroes_staging/bebop/bebop.vmdl_c")!;
pkg.ReadEntry(mdlEntry, out var mdlBytes);
using (var res = new Resource())
using (var ms = new MemoryStream(mdlBytes))
{
    res.Read(ms);
    var fileLoader = new GameFileLoader(pkg, vpkPath);
    var exporter = new GltfModelExporter(fileLoader)
    {
        ProgressReporter = new Progress<string>(_ => { }),
        ExportAnimations = true,
        ExportMaterials = true,
        AdaptTextures = false,
        SatelliteImages = false
    };
    var glbPath = Path.Combine(outRoot, "bebop.glb");
    exporter.Export(res, glbPath);
    Console.WriteLine($"  Exported: {glbPath} ({new FileInfo(glbPath).Length:N0} bytes)");
}

// 2. Extract compiled model, skeleton, and all primary-fire / aiming clips
Console.WriteLine("\n=== [2/3] Extracting compiled skeleton & firing/aiming .vnmclip_c files ===");
var filesToExtract = new[]
{
    "models/heroes_staging/bebop/bebop.vmdl_c",
    "models/heroes_staging/bebop/bebop.vnmskel_c",
    "models/heroes_staging/bebop/clips/aim_weapon_idle.vnmclip_c",
    "models/heroes_staging/bebop/clips/aim_weapon_idle.vnmclip+non_additive.vnmclip_c",
    "models/heroes_staging/bebop/clips/aim_weapon_run.vnmclip_c",
    "models/heroes_staging/bebop/clips/aim_weapon_run.vnmclip+non_additive.vnmclip_c",
    "models/heroes_staging/bebop/clips/shoot_idle.vnmclip_c",
    "models/heroes_staging/bebop/clips/shoot_idle.vnmclip+non_additive.vnmclip_c",
    "models/heroes_staging/bebop/clips/weapon_arm_shoot_intro.vnmclip_c",
    "models/heroes_staging/bebop/clips/weapon_arm_shoot_loop.vnmclip_c",
    "models/heroes_staging/bebop/clips/weapon_arm_shoot_exit.vnmclip_c",
    "models/heroes_staging/bebop/clips/weapon_arm_open.vnmclip_c",
    "models/heroes_staging/bebop/clips/weapon_arm_open_loop.vnmclip_c",
    "models/heroes_staging/bebop/clips/weapon_arm_close_loop.vnmclip_c",
};

var metrics = new StringBuilder();
metrics.AppendLine("=== BEBOP FIRING & AIMING CLIP METRICS FOR BLENDER ===");
metrics.AppendLine("Rule: Match exact FPS & Frame Count in Blender before exporting to CSDK!");
metrics.AppendLine();

foreach (var path in filesToExtract)
{
    var e = pkg.FindEntry(path);
    if (e == null) { Console.WriteLine($"  SKIP (not found): {path}"); continue; }
    pkg.ReadEntry(e, out var bytes);
    var dest = Path.Combine(rawDir, path.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
    File.WriteAllBytes(dest, bytes);
    Console.WriteLine($"  Extracted: {path} ({bytes.Length:N0} bytes)");

    if (path.EndsWith(".vnmclip_c"))
    {
        using var r = new Resource();
        using var ms = new MemoryStream(bytes);
        r.Read(ms);
        var txt = r.DataBlock?.ToString() ?? "";
        string frames = ExtractField(txt, "m_nNumFrames");
        string dur = ExtractField(txt, "m_flDuration");
        string fpsStr = "?";
        if (int.TryParse(frames, out int f) && double.TryParse(dur, System.Globalization.CultureInfo.InvariantCulture, out double d) && d > 0)
            fpsStr = $"{(f - 1) / d:F2}";
        metrics.AppendLine($"{Path.GetFileName(path),-52} | Frames: {frames,4} | Duration: {dur,9}s | FPS: {fpsStr}");
    }
}

var metricsPath = Path.Combine(outRoot, "CLIP_METRICS.txt");
File.WriteAllText(metricsPath, metrics.ToString());
Console.WriteLine($"\n=== [3/3] Wrote {metricsPath} ===");
Console.WriteLine(metrics.ToString());

static string ExtractField(string text, string key)
{
    foreach (var line in text.Split('\n'))
    {
        var t = line.Trim();
        if (t.StartsWith(key + " ="))
            return t[(key.Length + 2)..].Trim();
    }
    return "?";
}
