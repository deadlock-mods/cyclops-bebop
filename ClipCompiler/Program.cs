using System.Diagnostics;
using System.Text.RegularExpressions;
using SteamDatabase.ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.IO;

var vpkPath = @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\citadel\pak01_dir.vpk";
var cs2Bin = @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64";
var csdkRoot = @"D:\Mods\DeadlockMods\CSDK13\Reduced_CSDK_13";
var addonClipsDir = Path.Combine(csdkRoot, "content", "citadel_addons", "cyclops_bebop", "models", "heroes_staging", "bebop", "clips");
var gameClipsDir = Path.Combine(csdkRoot, "game", "citadel_addons", "cyclops_bebop", "models", "heroes_staging", "bebop", "clips");
var customClipsDir = @"d:\Mods\DeadlockMods\CyclopsBebop\custom_clips";
var workDir = @"d:\Mods\DeadlockMods\CyclopsBebop\blender_workspace\orig_dmx";
Directory.CreateDirectory(workDir);
Directory.CreateDirectory(customClipsDir);

using var pkg = new Package();
pkg.Read(vpkPath);
var loader = new GameFileLoader(pkg, vpkPath);

// 1. Extract out_of_combat_stand_idle to get Bebop's natural resting-hand pose for the Ultimate
var restKv2 = ExtractToKv2(pkg, loader, cs2Bin, workDir, "models/heroes_staging/bebop/clips/out_of_combat_stand_idle.vnmclip_c");
var restQuatsAll = ParseFirstQuats(File.ReadAllText(restKv2));
var restingArmPose = FilterRightArmChannels(restQuatsAll);
Console.WriteLine($"Loaded {restingArmPose.Count} resting right-arm/finger channels from out_of_combat_stand_idle.");

// 2. Patch all 16 original hyperbeam_* clips: keep 100% original Ulti legs/torso/walk, replace ONLY right arm with resting pose!
var hyperbeamClips = new[]
{
    "hyperbeam_charge.vnmclip_c",
    "hyperbeam_charge_idle.vnmclip_c",
    "hyperbeam_charge_loop.vnmclip_c",
    "hyperbeam_fire.vnmclip_c",
    "hyperbeam_fire_idle.vnmclip_c",
    "hyperbeam_fire_loop.vnmclip_c",
    "hyperbeam_stand_idle.vnmclip_c",
    "hyperbeam_run_center.vnmclip_c",
    "hyperbeam_run_n.vnmclip_c",
    "hyperbeam_run_ne.vnmclip_c",
    "hyperbeam_run_e.vnmclip_c",
    "hyperbeam_run_se.vnmclip_c",
    "hyperbeam_run_s.vnmclip_c",
    "hyperbeam_run_sw.vnmclip_c",
    "hyperbeam_run_w.vnmclip_c",
    "hyperbeam_run_nw.vnmclip_c",
};

var vnmclipPathsToCompile = new List<string>();
foreach (var clipName in hyperbeamClips)
{
    var vpkEntryPath = "models/heroes_staging/bebop/clips/" + clipName;
    if (pkg.FindEntry(vpkEntryPath) == null) { Console.WriteLine($"  SKIP: {clipName}"); continue; }
    var baseName = clipName[..^".vnmclip_c".Length];
    var origKv2 = ExtractToKv2(pkg, loader, cs2Bin, workDir, vpkEntryPath);

    var kv2Text = File.ReadAllText(origKv2);
    int replaced = 0;
    foreach (var (chanName, quatVal) in restingArmPose)
    {
        var chanRx = new Regex(
            @"(""DmeChannel""\s*\{[^\{]*""name""\s*""string""\s*""" + Regex.Escape(chanName) + @"""[^\{]*""toAttribute""\s*""string""\s*""orientation"".*?""values""\s*""quaternion_array""\s*\[)(.*?)(\])",
            RegexOptions.Singleline);
        kv2Text = chanRx.Replace(kv2Text, m =>
        {
            replaced++;
            var replacedInner = Regex.Replace(m.Groups[2].Value, @"""[^""]+""", $"\"{quatVal}\"");
            return m.Groups[1].Value + replacedInner + m.Groups[3].Value;
        }, 1);
    }
    Console.WriteLine($"  {baseName,-28} -> patched {replaced} right-arm channels (Ulti walk/stance 100% original!)");

    var patchedKv2 = Path.Combine(workDir, baseName + "_patched_kv2.dmx");
    var finalBinDmx = Path.Combine(addonClipsDir, baseName + ".dmx");
    var finalVnmClip = Path.Combine(addonClipsDir, baseName + ".vnmclip");
    File.WriteAllText(patchedKv2, kv2Text);
    RunTool(Path.Combine(cs2Bin, "dmxconvert.exe"), $"-i \"{patchedKv2}\" -o \"{finalBinDmx}\" -oe binary");

    var vnmClipText =
        "<!-- kv3 encoding:text:version{e21c7f3c-8a33-41c5-9977-a76d3a32aa0d} format:generic:version{7412167c-06e9-4698-aff2-e63eb59037e7} -->\n" +
        "{\n" +
        "\t_class = \"CNmClipDocument\"\n" +
        "\tm_nVersion = 2\n" +
        $"\tm_sourceFilename = \"models/heroes_staging/bebop/clips/{baseName}.dmx\"\n" +
        "\tm_animationSkeletonName = \"models/heroes_staging/bebop/bebop.vnmskel\"\n" +
        "\tm_bonesToSampleInModelSpace = [  ]\n" +
        "\tm_eventTracks = [  ]\n" +
        "}\n";
    File.WriteAllText(finalVnmClip, vnmClipText);
    vnmclipPathsToCompile.Add(finalVnmClip);
}

Console.WriteLine($"\nCompiling {vnmclipPathsToCompile.Count} Hyper Beam resting-arm clips with CSDK 13...");
var iArgs = string.Join(" ", vnmclipPathsToCompile.Select(p => $"-i \"{p}\""));
RunTool(Path.Combine(csdkRoot, "game", "bin", "win64", "resourcecompiler.exe"),
    $"-game \"{Path.Combine(csdkRoot, "game", "citadel")}\" -addon cyclops_bebop -f {iArgs}");

foreach (var p in vnmclipPathsToCompile)
{
    var name = Path.GetFileName(p) + "_c";
    File.Copy(Path.Combine(gameClipsDir, name), Path.Combine(customClipsDir, name), overwrite: true);
}
Console.WriteLine($"ALL {vnmclipPathsToCompile.Count} HYPER BEAM CLIPS COMPILED & COPIED TO custom_clips!");

static string ExtractToKv2(Package pkg, GameFileLoader loader, string cs2Bin, string workDir, string vpkEntryPath)
{
    var baseName = Path.GetFileName(vpkEntryPath)[..^".vnmclip_c".Length];
    var origKv2 = Path.Combine(workDir, baseName + "_orig_kv2.dmx");
    if (File.Exists(origKv2)) return origKv2;

    var entry = pkg.FindEntry(vpkEntryPath)!;
    pkg.ReadEntry(entry, out var bytes);
    using var res = new Resource();
    res.FileName = vpkEntryPath;
    using var ms = new MemoryStream(bytes);
    res.Read(ms);
    var cf = FileExtract.Extract(res, loader);
    var dmxSub = cf.SubFiles.First(s => s.FileName.EndsWith(".dmx", StringComparison.OrdinalIgnoreCase));
    var origBin = Path.Combine(workDir, baseName + "_orig.dmx");
    File.WriteAllBytes(origBin, dmxSub.Extract());
    RunTool(Path.Combine(cs2Bin, "dmxconvert.exe"), $"-i \"{origBin}\" -o \"{origKv2}\" -oe keyvalues2");
    return origKv2;
}

static Dictionary<string, string> FilterRightArmChannels(Dictionary<string, string> all)
{
    var res = new Dictionary<string, string>();
    foreach (var (chan, val) in all)
    {
        if (!chan.EndsWith("_R_o", StringComparison.OrdinalIgnoreCase)) continue;
        if (chan.StartsWith("clavicle_", StringComparison.OrdinalIgnoreCase) ||
            chan.StartsWith("arm_", StringComparison.OrdinalIgnoreCase) ||
            chan.StartsWith("hand_", StringComparison.OrdinalIgnoreCase) ||
            chan.StartsWith("finger_", StringComparison.OrdinalIgnoreCase))
            res[chan] = val;
    }
    return res;
}

static Dictionary<string, string> ParseFirstQuats(string text)
{
    var result = new Dictionary<string, string>();
    var rx = new Regex(@"""DmeChannel""\s*\{[^\{]*""name""\s*""string""\s*""([^""]+_o)""[^\{]*""toAttribute""\s*""string""\s*""orientation"".*?""values""\s*""quaternion_array""\s*\[\s*""([^""]+)""", RegexOptions.Singleline);
    foreach (Match m in rx.Matches(text))
        result[m.Groups[1].Value] = m.Groups[2].Value;
    return result;
}

static void RunTool(string exe, string args)
{
    var psi = new ProcessStartInfo(exe, args)
    {
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true
    };
    using var p = Process.Start(psi)!;
    var stdout = p.StandardOutput.ReadToEnd();
    var stderr = p.StandardError.ReadToEnd();
    p.WaitForExit();
    if (p.ExitCode != 0)
        throw new Exception($"{Path.GetFileName(exe)} failed (exit {p.ExitCode}):\n{stdout}\n{stderr}");
}
