using System.IO.Compression;
using System.Text;
using SteamDatabase.ValvePak;
using ValveKeyValue;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

var gameVpkPath = @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\citadel\pak01_dir.vpk";
var refVpkPath = @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\citadel\addons\snd-87336_pak78_dir.vpk";
var baseModVpkPath = @"d:\Mods\DeadlockMods\CyclopsBebop\output\pak99_dir.vpk";
var windupPcmPath = @"d:\Mods\DeadlockMods\CyclopsBebop\california_windup_pcm16.raw";
var loopPcmPath = @"d:\Mods\DeadlockMods\CyclopsBebop\california_loop_pcm16.raw";
var outputDir = @"d:\Mods\DeadlockMods\CyclopsBebop\output";
Directory.CreateDirectory(outputDir);

// ============================================================================
// 1. LOAD SEAMLESS 44.1kHz STEREO PCM16 TRACKS:
//    - Windup (0:36.00 -> 0:37.05, 1.05s): plays immediately on Ult cast (1.0s AbilityCastDelay)
//    - Loop   (0:37.00 -> 1:06.00, 29.0s): continues seamlessly when beam fires + 2.0s fade-out
// ============================================================================
const int sampleRate = 44100;
const int channels = 2;

var windupPcmBytes = File.ReadAllBytes(windupPcmPath);
int windupSamples = windupPcmBytes.Length / (channels * 2);
double windupDur = (double)windupSamples / sampleRate;

var loopPcmBytes = File.ReadAllBytes(loopPcmPath);
int loopSamples = loopPcmBytes.Length / (channels * 2);
double loopDur = (double)loopSamples / sampleRate;

Console.WriteLine($"=== [1/4] Loaded PCM16 tracks ===");
Console.WriteLine($"  Windup (0:36.00->0:37.05): {windupPcmBytes.Length:N0} bytes, {windupDur:F4}s");
Console.WriteLine($"  Loop   (0:37.00->1:06.00): {loopPcmBytes.Length:N0} bytes, {loopDur:F4}s");

// ============================================================================
// 2. COMPILE .VSND_C WITH EXACT RESOURCE VERSION 5 & BLOCK ORDER (RED2/DATA/CTRL)
// ============================================================================
Console.WriteLine("\n=== [2/4] Compiling PCM16 .vsnd_c (Version=5, RED2/DATA/CTRL exact match) ===");
using var refPkg = new Package();
refPkg.Read(refVpkPath);
var refEntry = refPkg.FindEntry("sounds/abilities/bebop/a4_hyper_beam/bebop_a4_hyperbeam_lp_01.vsnd_c")
    ?? throw new Exception("Reference vsnd_c not found!");
refPkg.ReadEntry(refEntry, out var refVsndBytes);

byte[] compiledWindupVsnd = BuildPcm16VsndFromTemplate(refVsndBytes, windupPcmBytes, sampleRate, channels, windupSamples, windupDur);
byte[] compiledLoopVsnd = BuildPcm16VsndFromTemplate(refVsndBytes, loopPcmBytes, sampleRate, channels, loopSamples, loopDur);

VerifyVsnd("Windup", compiledWindupVsnd, windupPcmBytes.Length);
VerifyVsnd("Loop", compiledLoopVsnd, loopPcmBytes.Length);

// ============================================================================
// 3. PATCH soundevents/hero/bebop.vsndevts_c (WINDUP + LOOP SEAMLESS + 2.0s FADE-OUT)
// ============================================================================
Console.WriteLine("\n=== [3/4] Patching soundevents/hero/bebop.vsndevts_c (Windup instant start + Loop 2.0s fade-out) ===");
using var gamePkg = new Package();
gamePkg.Read(gameVpkPath);
var evPath = "soundevents/hero/bebop.vsndevts_c";
var evEntry = gamePkg.FindEntry(evPath) ?? throw new Exception("bebop.vsndevts_c not found!");
gamePkg.ReadEntry(evEntry, out var origEvBytes);

byte[] patchedEvBytes;
using (var evRes = new Resource())
using (var evMs = new MemoryStream(origEvBytes))
{
    evRes.Read(evMs);
    var evBlock = (BinaryKV3)evRes.DataBlock!;

    // Windup plays immediately when pressing 4 (0:36.00 -> 0:37.05) with zero pitch randomization
    var windupEv = evBlock.Data.Root["Bebop.HyperBeam.Windup"];
    windupEv["vsnd_duration"] = (KVObject)windupDur;
    windupEv["volume"] = (KVObject)1.5;
    windupEv["pitch_rand_min"] = (KVObject)0.0;
    windupEv["pitch_rand_max"] = (KVObject)0.0;

    // Loop continues seamlessly at t=1.00s (0:37.00 -> 1:06.00) with smooth 2.0s fade-out on end/cancel
    var loopEv = evBlock.Data.Root["Bebop.HyperBeam.Loop"];
    loopEv["vsnd_duration"] = (KVObject)loopDur;
    loopEv["volume"] = (KVObject)1.5;
    loopEv["volume_fade_in"] = (KVObject)0.05;
    loopEv["volume_fade_out"] = (KVObject)2.0;

    using var outEvMs = new MemoryStream();
    evRes.Serialize(outEvMs);
    patchedEvBytes = outEvMs.ToArray();
}

// ============================================================================
// 4. MERGE VISUAL CYCLOPS MOD + WINDUP_01..02 + LP_01..08 + SOUNDEVENT INTO VPK & ZIP
// ============================================================================
Console.WriteLine("\n=== [4/4] Packaging Cyclops Bebop + California Ult Audio VPK & ZIP ===");
var modFiles = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

using (var basePkg = new Package())
{
    basePkg.Read(baseModVpkPath);
    foreach (var list in basePkg.Entries!.Values)
    {
        foreach (var e in list)
        {
            basePkg.ReadEntry(e, out var data, validateCrc: true);
            modFiles[e.GetFullPath()] = data;
        }
    }
}

for (int i = 1; i <= 2; i++)
{
    modFiles[$"sounds/abilities/bebop/a4_hyper_beam/bebop_a4_hyperbeam_windup_0{i}.vsnd_c"] = compiledWindupVsnd;
}
for (int i = 1; i <= 8; i++)
{
    modFiles[$"sounds/abilities/bebop/a4_hyper_beam/bebop_a4_hyperbeam_lp_0{i}.vsnd_c"] = compiledLoopVsnd;
}
modFiles[evPath] = patchedEvBytes;

var vpkOutPath = Path.Combine(outputDir, "Cyclops_Bebop_OpticBlast_CaliforniaUlt.vpk");
var zipOutPath = Path.Combine(outputDir, "Cyclops_Bebop_OpticBlast_CaliforniaUlt.zip");

BuildVpkV1(modFiles, vpkOutPath);

if (File.Exists(zipOutPath)) File.Delete(zipOutPath);
using (var zip = ZipFile.Open(zipOutPath, ZipArchiveMode.Create))
{
    zip.CreateEntryFromFile(vpkOutPath, "pak99_dir.vpk", CompressionLevel.Optimal);
    var readmePath = @"d:\Mods\DeadlockMods\CyclopsBebop\README.txt";
    if (File.Exists(readmePath))
        zip.CreateEntryFromFile(readmePath, "README.txt", CompressionLevel.Optimal);
}

using (var checkPkg = new Package())
{
    checkPkg.Read(vpkOutPath);
    int count = 0;
    foreach (var list in checkPkg.Entries!.Values)
    {
        foreach (var e in list)
        {
            checkPkg.ReadEntry(e, out _, validateCrc: true);
            count++;
        }
    }
    Console.WriteLine($"  VPK Verification PASSED! {count} entries read & CRC32-verified.");
}

Console.WriteLine($"  Output VPK: {vpkOutPath} ({new FileInfo(vpkOutPath).Length:N0} bytes)");
Console.WriteLine($"  Output ZIP: {zipOutPath} ({new FileInfo(zipOutPath).Length:N0} bytes)");
Console.WriteLine("\nDONE!");

// ============================================================================
// HELPERS
// ============================================================================

static byte[] BuildPcm16VsndFromTemplate(
    byte[] templateVsndBytes,
    byte[] rawPcmBytes,
    int sampleRate,
    int channels,
    int sampleCount,
    double durationSec)
{
    using var res = new Resource();
    using var inMs = new MemoryStream(templateVsndBytes);
    res.Read(inMs);

    var red2Block = res.Blocks.First(b => b.Type.ToString() == "RED2");
    var ctrlBlock = (BinaryKV3)res.Blocks.First(b => b.Type.ToString() == "CTRL");

    // Preserve exact Resource HeaderVersion (12) and Version (5!) from template!
    ushort headerVersion = BitConverter.ToUInt16(templateVsndBytes, 4);
    ushort resourceVersion = BitConverter.ToUInt16(templateVsndBytes, 6);

    var red2Bytes = new byte[red2Block.Size];
    Buffer.BlockCopy(templateVsndBytes, (int)red2Block.Offset, red2Bytes, 0, (int)red2Block.Size);

    var root = ctrlBlock.Data.Root;
    var vSound = root["m_vSound"];
    vSound["m_nRate"] = (KVObject)sampleRate;
    vSound["m_nFormat"] = (KVObject)"PCM16";
    vSound["m_nChannels"] = (KVObject)channels;
    vSound["m_nLoopStart"] = (KVObject)(-1);
    vSound["m_nLoopEnd"] = (KVObject)0;
    vSound["m_nSampleCount"] = (KVObject)sampleCount;
    vSound["m_flDuration"] = (KVObject)(float)durationSec;
    vSound["m_nStreamingSize"] = (KVObject)rawPcmBytes.Length;

    using var ctrlMs = new MemoryStream();
    ctrlBlock.Serialize(ctrlMs);
    var ctrlBytes = ctrlMs.ToArray();

    // EXACT Source 2 .vsnd_c v5 layout matching reference snd-87336_pak78_dir.vpk:
    // Header (16 bytes): FileSize = ctrlOffset + ctrlBytes.Length, HeaderVersion=12, Version=5, BlockOffset=8, BlockCount=3
    // Block[0] @ 16: RED2 -> offset 64, size red2Bytes.Length
    // Block[1] @ 28: DATA -> offset ctrlOffset (896), size 0
    // Block[2] @ 40: CTRL -> offset ctrlOffset (896), size ctrlBytes.Length
    // Streaming PCM16 payload starts immediately at ctrlOffset + ctrlBytes.Length!
    int red2Offset = 64;
    int ctrlOffset = red2Offset + red2Bytes.Length;
    ctrlOffset += (16 - (ctrlOffset % 16)) % 16;
    int streamOffset = ctrlOffset + ctrlBytes.Length;

    using var outMs = new MemoryStream();
    using var w = new BinaryWriter(outMs);

    w.Write((uint)streamOffset);
    w.Write(headerVersion);
    w.Write(resourceVersion); // 5!
    w.Write((uint)8);
    w.Write((uint)3);

    // Block[0]: RED2 (rel offset field @ 20)
    w.Write(Encoding.ASCII.GetBytes("RED2"));
    w.Write((uint)(red2Offset - 20));
    w.Write((uint)red2Bytes.Length);

    // Block[1]: DATA (rel offset field @ 32) -> points to ctrlOffset (896), size 0!
    w.Write(Encoding.ASCII.GetBytes("DATA"));
    w.Write((uint)(ctrlOffset - 32));
    w.Write((uint)0);

    // Block[2]: CTRL (rel offset field @ 44) -> points to ctrlOffset (896), size ctrlBytes.Length!
    w.Write(Encoding.ASCII.GetBytes("CTRL"));
    w.Write((uint)(ctrlOffset - 44));
    w.Write((uint)ctrlBytes.Length);

    while (outMs.Position < red2Offset) w.Write((byte)0);
    w.Write(red2Bytes);

    while (outMs.Position < ctrlOffset) w.Write((byte)0);
    w.Write(ctrlBytes);

    // Raw PCM16 payload starts immediately at streamOffset
    w.Write(rawPcmBytes);

    return outMs.ToArray();
}

static void BuildVpkV1(Dictionary<string, byte[]> files, string outputPath)
{
    var tree = new SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, byte[]>>>(StringComparer.Ordinal);
    foreach (var (rawPath, data) in files)
    {
        var norm = rawPath.Replace('\\', '/').TrimStart('/');
        int lastSlash = norm.LastIndexOf('/');
        string dir = lastSlash >= 0 ? norm[..lastSlash] : " ";
        string file = lastSlash >= 0 ? norm[(lastSlash + 1)..] : norm;
        int lastDot = file.LastIndexOf('.');
        string name = lastDot >= 0 ? file[..lastDot] : file;
        string ext = lastDot >= 0 ? file[(lastDot + 1)..] : " ";

        if (!tree.TryGetValue(ext, out var dirs)) tree[ext] = dirs = new(StringComparer.Ordinal);
        if (!dirs.TryGetValue(dir, out var names)) dirs[dir] = names = new(StringComparer.Ordinal);
        names[name] = data;
    }

    var dataBlobs = new List<byte[]>();
    using var treeMs = new MemoryStream();
    using var tw = new BinaryWriter(treeMs, Encoding.UTF8);

    uint currentOffset = 0;
    foreach (var (ext, dirs) in tree)
    {
        tw.Write(Encoding.UTF8.GetBytes(ext));
        tw.Write((byte)0);
        foreach (var (dir, names) in dirs)
        {
            tw.Write(Encoding.UTF8.GetBytes(dir));
            tw.Write((byte)0);
            foreach (var (name, data) in names)
            {
                tw.Write(Encoding.UTF8.GetBytes(name));
                tw.Write((byte)0);

                uint crc = ComputeCrc32(data);
                tw.Write(crc);
                tw.Write((ushort)0);
                tw.Write((ushort)0x7fff);
                tw.Write(currentOffset);
                tw.Write((uint)data.Length);
                tw.Write((ushort)0xffff);

                dataBlobs.Add(data);
                currentOffset += (uint)data.Length;
            }
            tw.Write((byte)0);
        }
        tw.Write((byte)0);
    }
    tw.Write((byte)0);

    var treeBytes = treeMs.ToArray();
    using var fs = File.Create(outputPath);
    using var fw = new BinaryWriter(fs);
    fw.Write((uint)0x55aa1234);
    fw.Write((uint)1);
    fw.Write((uint)treeBytes.Length);
    fw.Write(treeBytes);
    foreach (var blob in dataBlobs)
        fw.Write(blob);
}

static uint ComputeCrc32(byte[] data)
{
    uint crc = 0xFFFFFFFFu;
    foreach (byte b in data)
    {
        crc ^= b;
        for (int i = 0; i < 8; i++)
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : (crc >> 1);
    }
    return ~crc;
}

static void VerifyVsnd(string label, byte[] compiledVsnd, int expectedPcmLen)
{
    using var verifyRes = new Resource();
    using var verifyMs = new MemoryStream(compiledVsnd);
    verifyRes.Read(verifyMs);
    var vSnd = (Sound)verifyRes.DataBlock!;
    var extracted = vSnd.GetSound();
    Console.WriteLine($"  Verified {label} .vsnd_c: Version={verifyRes.Version}, Type={vSnd.SoundType}, Rate={vSnd.SampleRate}Hz, Ch={vSnd.Channels}, Bits={vSnd.Bits}, Dur={vSnd.Duration:F4}s, StreamSize={vSnd.StreamingDataSize}, Extracted={extracted.Length:N0}");
    if (verifyRes.Version != 5)
        throw new Exception($"Expected Resource Version 5, got {verifyRes.Version}");
    if (vSnd.StreamingDataSize != expectedPcmLen)
        throw new Exception($"StreamingDataSize mismatch: {vSnd.StreamingDataSize} vs {expectedPcmLen}");
}
