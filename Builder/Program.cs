using System.IO.Compression;
using System.Text;
using SteamDatabase.ValvePak;
using ValveKeyValue;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

var vpkPath = @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock\game\citadel\pak01_dir.vpk";
var outputDir = @"d:\Mods\DeadlockMods\CyclopsBebop\output";
Directory.CreateDirectory(outputDir);

using var package = new Package();
package.Read(vpkPath);

var modFiles = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

// ============================================================================
// 1. PATCH BEBOP.VMDL_C: MOVE MUZZLE ATTACHMENTS TO HEAD (EYE/VISOR POSITION)
// ============================================================================
Console.WriteLine("=== [1/4] Patching models/heroes_staging/bebop/bebop.vmdl_c ===");
var mdlInternalPath = "models/heroes_staging/bebop/bebop.vmdl_c";
var mdlEntry = package.FindEntry(mdlInternalPath) ?? throw new Exception("bebop.vmdl_c not found!");
package.ReadEntry(mdlEntry, out var origMdlBytes);

byte[] patchedMdlBytes = PatchBebopModelAttachments(origMdlBytes);

// Verify patched model by reading it back with VRF
using (var verifyRes = new Resource())
using (var verifyMs = new MemoryStream(patchedMdlBytes))
{
    verifyRes.Read(verifyMs);
    var vMdl = (Model)verifyRes.DataBlock!;
    foreach (var attName in new[] { "muzzle_flash", "muzzle_fx", "muzzle_static_fx", "hook" })
    {
        if (vMdl.Attachments.TryGetValue(attName, out var att))
        {
            var inf = att[0];
            Console.WriteLine($"  Verified attachment '{attName}': bone={inf.Name}, offset={inf.Offset}, rot={inf.Rotation}");
        }
    }
}
modFiles[mdlInternalPath] = patchedMdlBytes;

// ============================================================================
// 2. RECOLOR ULTIMATE HYPER BEAM PARTICLES & MATERIALS TO CYCLOPS RUBY-RED
// ============================================================================
Console.WriteLine("\n=== [2/4] Recoloring Ultimate Hyper Beam (.vpcf_c & .vmat_c) ===");
int ultVpcfModified = 0;
int ultColorsChanged = 0;
int vmatModified = 0;

foreach (var kv in package.Entries)
{
    foreach (var entry in kv.Value)
    {
        var full = entry.GetFullPath();
        if (full.StartsWith("particles/abilities/bebop/bebop_laser_beam", StringComparison.OrdinalIgnoreCase) &&
            full.EndsWith(".vpcf_c", StringComparison.OrdinalIgnoreCase))
        {
            package.ReadEntry(entry, out var bytes);
            var (newBytes, changed) = RecolorParticle(bytes, isUltimate: true);
            if (changed > 0)
            {
                VerifyResource(newBytes, full);
                modFiles[full] = newBytes;
                ultVpcfModified++;
                ultColorsChanged += changed;
            }
        }
        else if (full.Contains("bebop_laser", StringComparison.OrdinalIgnoreCase) &&
                 full.EndsWith(".vmat_c", StringComparison.OrdinalIgnoreCase))
        {
            package.ReadEntry(entry, out var bytes);
            var (newBytes, changed) = RecolorMaterial(bytes);
            if (changed)
            {
                VerifyResource(newBytes, full);
                modFiles[full] = newBytes;
                vmatModified++;
            }
        }
    }
}
Console.WriteLine($"  Modified {ultVpcfModified} Ultimate .vpcf_c files ({ultColorsChanged} color fields remapped to ruby-red) + {vmatModified} .vmat_c files.");

// ============================================================================
// 3. ENHANCE PRIMARY WEAPON BEAM & MUZZLE FLASH TO CYCLOPS RUBY-RED
// ============================================================================
Console.WriteLine("\n=== [3/4] Enhancing Primary Weapon Laser & Visor Flash (.vpcf_c) ===");
int wpnVpcfModified = 0;
int wpnColorsChanged = 0;

foreach (var kv in package.Entries)
{
    foreach (var entry in kv.Value)
    {
        var full = entry.GetFullPath();
        if (full.StartsWith("particles/weapon_fx/bebop/", StringComparison.OrdinalIgnoreCase) &&
            full.EndsWith(".vpcf_c", StringComparison.OrdinalIgnoreCase))
        {
            package.ReadEntry(entry, out var bytes);
            var (newBytes, changed) = RecolorParticle(bytes, isUltimate: false);
            if (changed > 0)
            {
                VerifyResource(newBytes, full);
                modFiles[full] = newBytes;
                wpnVpcfModified++;
                wpnColorsChanged += changed;
            }
        }
    }
}
Console.WriteLine($"  Modified {wpnVpcfModified} Weapon .vpcf_c files ({wpnColorsChanged} color fields tuned to ruby-red).");

// ============================================================================
// 4. SWAP ULTIMATE HYPER BEAM ANIMATIONS TO RESTING-HAND (OUT-OF-COMBAT) CLIPS
// ============================================================================
Console.WriteLine("\n=== [4/5] Swapping Ultimate Hyper Beam animations to resting-hand clips ===");
const string clipBase = "models/heroes_staging/bebop/clips/";
var animSwaps = new Dictionary<string, string>
{
    // Keep Bebop's right hand closed (with fingers, not transforming into a gun barrel) during Ult & primary
    ["weapon_arm_hyperbeam_open.vnmclip_c"]      = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_hyperbeam_open_loop.vnmclip_c"] = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_hyperbeam_fire.vnmclip_c"]      = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_hyperbeam_close.vnmclip_c"]     = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_open.vnmclip_c"]                = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_open_loop.vnmclip_c"]           = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_shoot_intro.vnmclip_c"]         = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_shoot_loop.vnmclip_c"]          = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_shoot_exit.vnmclip_c"]          = "weapon_arm_close_loop.vnmclip_c",
    ["weapon_arm_zoomed.vnmclip_c"]              = "weapon_arm_close_loop.vnmclip_c",
};

int animSwapped = 0;
foreach (var (targetClip, sourceClip) in animSwaps)
{
    var srcEntry = package.FindEntry(clipBase + sourceClip)
        ?? throw new Exception($"Source resting clip not found: {sourceClip}");
    package.ReadEntry(srcEntry, out var clipBytes);
    modFiles[clipBase + targetClip] = clipBytes;
    animSwapped++;
}
Console.WriteLine($"  Swapped {animSwapped} animation clips (resting-hand Ult + closed-hand primary).");

// Pack custom Blender/CSDK-compiled .vnmclip_c animations if present
var customClipsDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "custom_clips"));
if (!Directory.Exists(customClipsDir))
    customClipsDir = @"d:\Mods\DeadlockMods\CyclopsBebop\custom_clips";
if (Directory.Exists(customClipsDir))
{
    int customPacked = 0;
    foreach (var clipFile in Directory.GetFiles(customClipsDir, "*.vnmclip_c"))
    {
        var clipName = Path.GetFileName(clipFile);
        var clipBytes = File.ReadAllBytes(clipFile);
        VerifyResource(clipBytes, clipBase + clipName);
        modFiles[clipBase + clipName] = clipBytes;
        Console.WriteLine($"  Packed custom animation: {clipBase + clipName} ({clipBytes.Length:N0} bytes)");
        customPacked++;
    }
    Console.WriteLine($"  Total custom .vnmclip_c animations packed: {customPacked}.");
}

// ============================================================================
// 5. PACKAGE INTO VPK v1 AND ZIP FOR DEADLOCK MOD MANAGER
// ============================================================================
Console.WriteLine($"\n=== [5/5] Packaging {modFiles.Count} files into VPK & ZIP ===");
var vpkOutPath = Path.Combine(outputDir, "pak99_dir.vpk");
var namedVpkPath = Path.Combine(outputDir, "Cyclops_Bebop_OpticBlast.vpk");
var zipOutPath = Path.Combine(outputDir, "Cyclops_Bebop_OpticBlast.zip");

BuildVpkV1(modFiles, vpkOutPath);
File.Copy(vpkOutPath, namedVpkPath, overwrite: true);

if (File.Exists(zipOutPath)) File.Delete(zipOutPath);
using (var zip = ZipFile.Open(zipOutPath, ZipArchiveMode.Create))
{
    zip.CreateEntryFromFile(vpkOutPath, "pak99_dir.vpk", CompressionLevel.Optimal);
    var readmePath = @"d:\Mods\DeadlockMods\CyclopsBebop\README.txt";
    if (File.Exists(readmePath))
        zip.CreateEntryFromFile(readmePath, "README.txt", CompressionLevel.Optimal);
}

// Verify VPK integrity with SteamDatabase.ValvePak (CRC32 check on every entry)
using (var checkPkg = new Package())
{
    checkPkg.Read(vpkOutPath);
    int totalEntries = 0;
    foreach (var list in checkPkg.Entries!.Values)
    {
        foreach (var e in list)
        {
            checkPkg.ReadEntry(e, out var verifiedData, validateCrc: true);
            totalEntries++;
        }
    }
    Console.WriteLine($"  VPK Verification PASSED! {totalEntries} entries read & CRC32-verified.");
}

Console.WriteLine($"  Output VPK (manual addons): {vpkOutPath} ({new FileInfo(vpkOutPath).Length:N0} bytes)");
Console.WriteLine($"  Output VPK (named):         {namedVpkPath}");
Console.WriteLine($"  Output ZIP (Mod Manager):   {zipOutPath} ({new FileInfo(zipOutPath).Length:N0} bytes)");
Console.WriteLine("\nDONE!");

// ============================================================================
// HELPER FUNCTIONS
// ============================================================================

static byte[] PatchBebopModelAttachments(byte[] origBytes)
{
    // Read original resource to parse MDAT blocks & get block layout
    using var res = new Resource();
    using var inMs = new MemoryStream(origBytes);
    res.Read(inMs);

    // Target attachments to move from arm weapon to Bebop's eye/visor on head bone
    // muzzle_flash + muzzle_fx = primary laser & Ult pre-fire glow; muzzle_static_fx = Ultimate Hyper Beam
    var targetAttachments = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "muzzle_flash",
        "muzzle_fx",
        "muzzle_static_fx"
    };

    // Original header fields:
    // 0x00: uint32 FileSize
    // 0x04: uint16 HeaderVersion (12)
    // 0x06: uint16 Version (1)
    // 0x08: uint32 BlockOffset (relative to 0x08, usually 8 -> starts at 0x10)
    // 0x0C: uint32 BlockCount
    uint headerVersion = BitConverter.ToUInt16(origBytes, 4);
    uint version = BitConverter.ToUInt16(origBytes, 6);
    uint blockOffsetRel = BitConverter.ToUInt32(origBytes, 8);
    uint blockCount = BitConverter.ToUInt32(origBytes, 12);

    if (blockCount != res.Blocks.Count)
        throw new Exception($"Block count mismatch: header={blockCount}, parsed={res.Blocks.Count}");

    var newBlockPayloads = new List<(string Type4, byte[] Payload)>();
    int patchedMdats = 0;

    for (int i = 0; i < res.Blocks.Count; i++)
    {
        var blk = res.Blocks[i];
        var typeStr = blk.Type.ToString();
        // Extract exact 4-char ASCII type from original block table
        int tableEntryPos = (int)(8 + blockOffsetRel) + i * 12;
        string rawType4 = Encoding.ASCII.GetString(origBytes, tableEntryPos, 4);

        if (rawType4 == "MDAT" && blk is Mesh mesh)
        {
            if (mesh.Data.ContainsKey("m_attachments"))
            {
                var attachments = mesh.Data["m_attachments"];
                foreach (var attKv in attachments.Children)
                {
                    var attEntry = attKv.Value;
                    var keyName = attEntry["key"]?.ToString() ?? "";
                    if (targetAttachments.Contains(keyName))
                    {
                        var val = attEntry["value"];
                        // Move to Bebop's head bone, centered on his eye/visor (slightly forward of 'mask')
                        val["m_influenceNames"] = KVObject.Array(new KVObject[] { "head", "", "" });
                        val["m_vInfluenceOffsets"] = KVObject.Array(new KVObject[]
                        {
                            KVObject.Array(new KVObject[] { 2.2, 6.5, 0.0 }),
                            KVObject.Array(new KVObject[] { 0.0, 0.0, 0.0 }),
                            KVObject.Array(new KVObject[] { 0.0, 0.0, 0.0 }),
                        });
                        val["m_vInfluenceRotations"] = KVObject.Array(new KVObject[]
                        {
                            KVObject.Array(new KVObject[] { 0.5, 0.5, 0.5, 0.5 }),
                            KVObject.Array(new KVObject[] { 0.0, 0.0, 0.0, 1.0 }),
                            KVObject.Array(new KVObject[] { 0.0, 0.0, 0.0, 1.0 }),
                        });
                        val["m_influenceWeights"] = KVObject.Array(new KVObject[] { 1.0, 0.0, 0.0 });
                        val["m_nInfluences"] = (KVObject)1;
                    }
                }
            }
            using var mdatMs = new MemoryStream();
            mesh.Serialize(mdatMs);
            newBlockPayloads.Add((rawType4, mdatMs.ToArray()));
            patchedMdats++;
        }
        else
        {
            // Copy original block bytes verbatim (bit-for-bit preservation of MVTX, MIDX, ANIM, PHYS, CTRL, DATA, etc.)
            var origSlice = new byte[blk.Size];
            Buffer.BlockCopy(origBytes, (int)blk.Offset, origSlice, 0, (int)blk.Size);
            newBlockPayloads.Add((rawType4, origSlice));
        }
    }
    Console.WriteLine($"  Patched {patchedMdats} MDAT blocks; preserved {res.Blocks.Count - patchedMdats} blocks byte-for-byte.");

    // Rebuild Source 2 Resource binary container
    using var outMs = new MemoryStream();
    using var w = new BinaryWriter(outMs);

    int dirStart = 16;
    int dataStart = dirStart + (int)blockCount * 12;
    // Align first block to 16 bytes
    int firstPad = (16 - (dataStart % 16)) % 16;
    dataStart += firstPad;

    var offsets = new uint[blockCount];
    var sizes = new uint[blockCount];
    long cursor = dataStart;
    for (int i = 0; i < blockCount; i++)
    {
        long pad = (16 - (cursor % 16)) % 16;
        cursor += pad;
        offsets[i] = (uint)cursor;
        sizes[i] = (uint)newBlockPayloads[i].Payload.Length;
        cursor += sizes[i];
    }
    uint totalFileSize = (uint)cursor;

    // Header (16 bytes)
    w.Write(totalFileSize);
    w.Write((ushort)headerVersion);
    w.Write((ushort)version);
    w.Write((uint)8); // BlockOffset relative to 0x08 -> 0x10
    w.Write(blockCount);

    // Block Directory Table
    for (int i = 0; i < blockCount; i++)
    {
        w.Write(Encoding.ASCII.GetBytes(newBlockPayloads[i].Type4));
        uint relOffFieldPos = (uint)(16 + i * 12 + 4);
        w.Write(offsets[i] - relOffFieldPos);
        w.Write(sizes[i]);
    }

    // Block Payloads (16-byte aligned)
    for (int i = 0; i < blockCount; i++)
    {
        while (outMs.Position < offsets[i]) w.Write((byte)0);
        w.Write(newBlockPayloads[i].Payload);
    }

    return outMs.ToArray();
}

static (byte[] Bytes, int Changed) RecolorParticle(byte[] origBytes, bool isUltimate)
{
    using var res = new Resource();
    using var inMs = new MemoryStream(origBytes);
    res.Read(inMs);

    var ps = (ParticleSystem)res.DataBlock!;
    int changed = RecolorKvTree(ps.Data, isUltimate);
    if (changed == 0) return (origBytes, 0);

    using var outMs = new MemoryStream();
    res.Serialize(outMs);
    return (outMs.ToArray(), changed);
}

static int RecolorKvTree(KVObject node, bool isUltimate)
{
    int changed = 0;
    if (node == null) return 0;

    if (node.ValueType == KVValueType.Collection)
    {
        var keys = new List<string>();
        foreach (var child in node)
            keys.Add(child.Key);

        foreach (var key in keys)
        {
            var val = node[key];
            if (val == null) continue;

            bool isColorKey = key.Equals("m_ConstantColor", StringComparison.OrdinalIgnoreCase) ||
                              key.Equals("m_ColorMin", StringComparison.OrdinalIgnoreCase) ||
                              key.Equals("m_ColorMax", StringComparison.OrdinalIgnoreCase) ||
                              key.Equals("m_ColorFade", StringComparison.OrdinalIgnoreCase) ||
                              key.Equals("m_Color", StringComparison.OrdinalIgnoreCase) ||
                              key.Equals("m_LiteralColor", StringComparison.OrdinalIgnoreCase);

            if (isColorKey && val.ValueType == KVValueType.Array)
            {
                var items = val.Children.Select(kv => kv.Value).ToList();
                if (items.Count == 3 || items.Count == 4)
                {
                    bool allNums = items.All(c =>
                        c.ValueType == KVValueType.Int64 ||
                        c.ValueType == KVValueType.Int32 ||
                        c.ValueType == KVValueType.UInt64 ||
                        c.ValueType == KVValueType.UInt32 ||
                        c.ValueType == KVValueType.FloatingPoint);

                    if (allNums)
                    {
                        double r = Convert.ToDouble(items[0]);
                        double g = Convert.ToDouble(items[1]);
                        double b = Convert.ToDouble(items[2]);
                        bool hasAlpha = items.Count == 4;
                        double a = hasAlpha ? Convert.ToDouble(items[3]) : 255.0;

                        // Check if values are 0..255 integer scale or 0..1 float scale
                        bool isFloat01 = items.Any(c => c.ValueType == KVValueType.FloatingPoint)
                                         && r <= 1.0 && g <= 1.0 && b <= 1.0;

                        var (nr, ng, nb, didChange) = RemapToCyclopsRed(r, g, b, isFloat01, isUltimate);
                        if (didChange)
                        {
                            if (isFloat01)
                            {
                                var arr = hasAlpha
                                    ? new KVObject[] { nr, ng, nb, a }
                                    : new KVObject[] { nr, ng, nb };
                                node[key] = KVObject.Array(arr);
                            }
                            else
                            {
                                var arr = hasAlpha
                                    ? new KVObject[] { (int)Math.Round(nr), (int)Math.Round(ng), (int)Math.Round(nb), (int)Math.Round(a) }
                                    : new KVObject[] { (int)Math.Round(nr), (int)Math.Round(ng), (int)Math.Round(nb) };
                                node[key] = KVObject.Array(arr);
                            }
                            changed++;
                            continue;
                        }
                    }
                }
            }

            changed += RecolorKvTree(val, isUltimate);
        }
    }
    else if (node.ValueType == KVValueType.Array)
    {
        foreach (var child in node.Children)
        {
            changed += RecolorKvTree(child.Value, isUltimate);
        }
    }

    return changed;
}

static (double R, double G, double B, bool Changed) RemapToCyclopsRed(double r, double g, double b, bool isFloat01, bool isUltimate)
{
    double scale = isFloat01 ? 1.0 : 255.0;
    double rn = r / scale;
    double gn = g / scale;
    double bn = b / scale;

    double max = Math.Max(rn, Math.Max(gn, bn));
    double min = Math.Min(rn, Math.Min(gn, bn));

    if (max <= 0.001) return (r, g, b, false); // Pure black

    double sat = (max - min) / max;

    // Preserve neutral grays / smoke / pure white
    if (sat < 0.10) return (r, g, b, false);

    // For primary weapon, only shift if it has notable green/blue (orange/yellow/purple/blue)
    if (!isUltimate && rn >= max * 0.95 && gn < rn * 0.35 && bn < rn * 0.35)
    {
        return (r, g, b, false); // Already pure ruby red
    }

    // Cyclops Ruby-Quartz Optic Blast:
    // Full red intensity from original max channel, very low green, slight ruby-crimson touch on bright cores
    double newRn = max;
    double newGn = min * (isUltimate ? 0.22 : 0.25);
    double newBn = min * (isUltimate ? 0.28 : 0.28);

    // Ensure high-brightness pastel cores (like white-lavender laser center) stay hot incandescent ruby-white
    if (min > 0.65)
    {
        newGn = Math.Min(0.75, min * 0.65);
        newBn = Math.Min(0.78, min * 0.70);
    }

    return (newRn * scale, newGn * scale, newBn * scale, true);
}

static (byte[] Bytes, bool Changed) RecolorMaterial(byte[] origBytes)
{
    using var res = new Resource();
    using var inMs = new MemoryStream(origBytes);
    res.Read(inMs);

    var mat = (Material)res.DataBlock!;
    bool changed = false;

    if (mat.Data.ContainsKey("m_vectorParams"))
    {
        var vecParams = mat.Data["m_vectorParams"];
        foreach (var pKv in vecParams.Children)
        {
            var p = pKv.Value;
            var name = p["m_name"]?.ToString() ?? "";
            if (name.Equals("g_vColorTint", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("g_vColorTint1", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("g_vSelfIllumTint1", StringComparison.OrdinalIgnoreCase))
            {
                p["m_value"] = KVObject.Array(new KVObject[] { 1.0, 0.12, 0.14, 1.0 });
                changed = true;
            }
        }
    }

    if (!changed) return (origBytes, false);

    using var outMs = new MemoryStream();
    res.Serialize(outMs);
    return (outMs.ToArray(), true);
}

static void VerifyResource(byte[] bytes, string label)
{
    using var r = new Resource();
    using var ms = new MemoryStream(bytes);
    r.Read(ms);
}

static void BuildVpkV1(Dictionary<string, byte[]> files, string outputPath)
{
    // Group by extension -> directory -> filename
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
                tw.Write((ushort)0);      // PreloadBytes
                tw.Write((ushort)0x7fff); // ArchiveIndex (in-dir)
                tw.Write(currentOffset);
                tw.Write((uint)data.Length);
                tw.Write((ushort)0xffff); // Terminator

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
    fw.Write((uint)0x55aa1234); // VPK signature
    fw.Write((uint)1);          // Version 1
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
