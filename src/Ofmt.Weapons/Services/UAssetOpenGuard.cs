using System.Text;
using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

/// <summary>
/// Preflight and postflight checks for reading assets, so broken or hostile files fail with a
/// clear "what happened + what to do" message instead of exhausting memory or crashing.
/// UAssetWorkbench.Open and the tree builder call these helpers.
/// </summary>
public static class UAssetOpenGuard
{
    public const int MinimumAssetBytes = 32;
    public const int MaxNameLength = 1024;
    public const int MaxTreeDepth = 128;
    public const int MaxCustomVersions = 100_000;

    // Absolute ceilings protect against allocations based on forged header counters.
    public const int MaxPlausibleNames = 5_000_000;
    public const int MaxPlausibleImports = 2_000_000;
    public const int MaxPlausibleExports = 2_000_000;

    private const uint UAssetMagic = 0x9E2A83C1;

    /// <summary>
    /// Checks extension and rejects .umap packages with a clear explanation.
    /// </summary>
    public static void EnsureSupportedPath(string fullPath)
    {
        var name = Path.GetFileName(fullPath);
        if (fullPath.EndsWith(".umap", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{name}' is an Unreal map/level package (.umap). OFMT's UAsset workbench reads and writes .uasset/.uexp assets only; it does not parse or modify maps. Open the level in Unreal Engine or UAssetGUI, or export individual assets (.uasset/.uexp) instead.");
        }

        if (!fullPath.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase) &&
            !fullPath.EndsWith(".uexp", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"'{name}' is not a .uasset or .uexp file. Choose an exported asset file (with its .uexp companion when split) or a .usmap mappings file.");
        }
    }

    /// <summary>
    /// Checks existence, size and the UAsset signature. For .uexp files only existence and size apply.
    /// </summary>
    public static void ValidateAssetFile(string fullPath, bool isUexp = false)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            throw new InvalidOperationException("Choose a .uasset or .uexp file.");
        }

        var name = Path.GetFileName(fullPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"Asset file not found: {fullPath}", fullPath);
        }

        var length = new FileInfo(fullPath).Length;
        if (length == 0)
        {
            if (isUexp)
            {
                throw new InvalidDataException(
                    $"'{name}' is empty (0 bytes). A split asset needs its payload; export both .uasset and .uexp again or remove the broken .uexp if the asset is single-file.");
            }

            throw new InvalidDataException(
                $"'{name}' is empty (0 bytes), so it contains no UAsset package. Export the asset again from FModel or copy the original file; nothing was opened.");
        }

        if (isUexp)
        {
            return;
        }

        if (length < MinimumAssetBytes)
        {
            throw new InvalidDataException(
                $"Could not read '{name}': the file is very small ({length} bytes) and may be truncated or corrupted. Export the asset again from FModel or copy the original file.");
        }

        var signature = new byte[4];
        using (var stream = File.OpenRead(fullPath))
        {
            if (stream.Read(signature, 0, 4) == 4 && BitConverter.ToUInt32(signature, 0) == UAssetMagic)
            {
                return;
            }
        }

        // No legacy signature (C1 83 2A 9E): cooked Zen/IoStore packages from FModel are valid assets too.
        var zen = ZenPackage.TryRead(fullPath, out var zenError);
        if (zen is not null)
        {
            return;
        }

        var zenDetail = string.IsNullOrWhiteSpace(zenError) ? string.Empty : $" ({zenError})";
        throw new InvalidDataException(
            $"Could not read '{name}': no legacy UAsset signature (C1 83 2A 9E) found, and the file is not a valid Zen-IoStore package{zenDetail}. " +
            "Check the engine version, re-export it from FModel, or copy the original .uasset again.");
    }

    /// <summary>
    /// Validates size/signature and, for versioned assets, reads the header counters before UAssetAPI
    /// allocates lists for them. Returns false when the header layout is unversioned or unreadable
    /// before the name map; UAssetAPI then handles the file and the post-read checks still run.
    /// </summary>
    public static bool ValidatePreflight(string fullPath, bool isUexp = false)
    {
        ValidateAssetFile(fullPath, isUexp);
        if (isUexp)
        {
            return false;
        }

        var name = Path.GetFileName(fullPath);
        var bytes = File.ReadAllBytes(fullPath);
        if (!ZenPackage.HasLegacySignature(bytes))
        {
            // Validated as Zen/IoStore in ValidateAssetFile; there is no legacy header to preflight.
            return false;
        }

        try
        {
            var p = 4;
            var legacy = ReadInt32(bytes, ref p, name);
            if (legacy != -4)
            {
                p += 4; // LegacyUE3Version
            }

            var ue4Raw = ReadInt32(bytes, ref p, name);
            if (ue4Raw <= 0)
            {
                // Unversioned asset: ObjectVersion comes from mappings, so the header layout is
                // only known to UAssetAPI after loading the mappings. Post-read checks cover it.
                return false;
            }

            var legacyCheck = legacy;
            var ue5Raw = 0;
            if (legacyCheck <= -8)
            {
                ue5Raw = ReadInt32(bytes, ref p, name);
            }

            p += 4; // FileVersionLicenseeUE
            var ue5 = (ObjectVersionUE5)ue5Raw;
            var ue4 = (ObjectVersion)ue4Raw;

            if (ue5 >= ObjectVersionUE5.PACKAGE_SAVED_HASH)
            {
                p += 20; // SavedHash
                p += 4; // SectionSixOffset
                RequireBytes(bytes, p, 0, name);
            }

            if (legacyCheck <= -2)
            {
                ReadCustomVersions(bytes, ref p, legacyCheck, name);
            }

            if (ue5 < ObjectVersionUE5.PACKAGE_SAVED_HASH)
            {
                p += 4; // SectionSixOffset
                RequireBytes(bytes, p, 0, name);
            }

            p = SkipFString(bytes, p, name); // FolderName
            var packageFlags = ReadUInt32(bytes, ref p, name);
            var isFilterEditorOnly = (packageFlags & 0x80000000u) != 0;

            var nameCount = ReadInt32(bytes, ref p, name);
            var nameOffset = ReadInt32(bytes, ref p, name);

            if (ue5 >= ObjectVersionUE5.ADD_SOFTOBJECTPATH_LIST)
            {
                p += 8; // SoftObjectPathsCount / Offset
                RequireBytes(bytes, p, 0, name);
            }

            if (!isFilterEditorOnly && ue4 >= ObjectVersion.VER_UE4_ADDED_PACKAGE_SUMMARY_LOCALIZATION_ID)
            {
                p = SkipFString(bytes, p, name); // LocalizationId (editor-only summary field)
            }

            if (ue4 >= ObjectVersion.VER_UE4_SERIALIZE_TEXT_IN_PACKAGES)
            {
                p += 8; // GatherableTextDataCount / Offset
                RequireBytes(bytes, p, 0, name);
            }

            var exportCount = ReadInt32(bytes, ref p, name);
            var exportOffset = ReadInt32(bytes, ref p, name);
            var importCount = ReadInt32(bytes, ref p, name);
            var importOffset = ReadInt32(bytes, ref p, name);

            ValidateHeaderCounts(name, bytes.Length, nameCount, nameOffset, importCount, importOffset, exportCount, exportOffset);
            ValidateNameMapTable(bytes, name, nameCount, nameOffset, ue4 >= ObjectVersion.VER_UE4_NAME_HASHES_SERIALIZED);
            return true;
        }
        catch (IndexOutOfRangeException)
        {
            throw CorruptHeader(name, "the package header ends before all summary fields are present");
        }
        catch (ArgumentException)
        {
            throw CorruptHeader(name, "the package header contains an invalid length");
        }
    }

    private static void ValidateNameMapTable(byte[] bytes, string fileName, int nameCount, int nameOffset, bool hasHashes)
    {
        if (nameCount == 0)
        {
            return;
        }

        if (nameOffset < 0 || nameOffset >= bytes.Length)
        {
            throw CorruptHeader(fileName, $"the name table offset ({nameOffset}) lies outside the {bytes.Length}-byte file");
        }

        var p = nameOffset;
        for (var i = 0; i < nameCount; i++)
        {
            if (p < 0 || p + 4 > bytes.Length)
            {
                throw CorruptHeader(fileName, $"name map entry #{i} starts outside the file");
            }

            var length = BitConverter.ToInt32(bytes, p);
            p += 4;
            if (length == 0 || length > 1_000_000 || length < -500_000)
            {
                throw CorruptHeader(fileName, $"name map entry #{i} reports an unrealistic length ({length})");
            }

            var charCount = length > 0 ? length : -length;
            var byteCount = length > 0 ? length : checked(charCount * 2);
            if (p + byteCount > bytes.Length)
            {
                throw CorruptHeader(fileName, $"name map entry #{i} extends past the end of the file");
            }

            var text = length > 0
                ? Encoding.UTF8.GetString(bytes, p, byteCount)
                : Encoding.Unicode.GetString(bytes, p, byteCount);
            var cleanText = text.TrimEnd('\0');
            if (cleanText.Contains('\0') || cleanText.Contains('\uFFFD'))
            {
                throw CorruptHeader(fileName, $"name map entry #{i} contains invalid UTF-8 or UTF-16 text");
            }

            p += byteCount;
            if (hasHashes)
            {
                if (p + 4 > bytes.Length)
                {
                    throw CorruptHeader(fileName, $"name map entry #{i} ends before its serialized hash");
                }

                p += 4;
            }
        }
    }

    /// <summary>
    /// Post-read check of the header counters against the actual .uasset size and table offsets.
    /// </summary>
    public static void ValidateHeaderCounts(
        string fileName,
        long fileBytes,
        int nameCount,
        int nameOffset,
        int importCount,
        int importOffset,
        int exportCount,
        int exportOffset)
    {
        if (fileBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fileBytes));
        }

        ValidateCount(fileName, fileBytes, "name", nameCount, nameOffset, MaxPlausibleNames, 3, checkOffset: true);
        ValidateCount(fileName, fileBytes, "import", importCount, importOffset, MaxPlausibleImports, 12, checkOffset: true);
        ValidateCount(fileName, fileBytes, "export", exportCount, exportOffset, MaxPlausibleExports, 24, checkOffset: true);
    }

    /// <summary>
    /// Count-only overload for post-read checks, where UAssetAPI has already parsed the tables.
    /// </summary>
    public static void ValidateHeaderCounts(
        string fileName,
        long fileBytes,
        int nameCount,
        int importCount,
        int exportCount)
    {
        if (fileBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fileBytes));
        }

        ValidateCount(fileName, fileBytes, "name", nameCount, 0, MaxPlausibleNames, 3, checkOffset: false);
        ValidateCount(fileName, fileBytes, "import", importCount, 0, MaxPlausibleImports, 12, checkOffset: false);
        ValidateCount(fileName, fileBytes, "export", exportCount, 0, MaxPlausibleExports, 24, checkOffset: false);
    }

    private static void ValidateCount(
        string fileName,
        long fileBytes,
        string label,
        int count,
        int offset,
        int absoluteMax,
        int minimumBytesPerEntry,
        bool checkOffset)
    {
        if (count < 0)
        {
            throw new InvalidDataException(
                $"Could not read '{fileName}': the header reports a negative {label} count ({count}). The file is probably corrupted or truncated; export it again from FModel or copy the original file.");
        }

        var relativeMax = Math.Max(4096L, fileBytes / minimumBytesPerEntry);
        var max = Math.Min(absoluteMax, relativeMax);
        if (count > max)
        {
            throw new InvalidDataException(
                $"Could not read '{fileName}': the header reports an unrealistic {label} count ({count}) for a {fileBytes}-byte file. The file is probably corrupted or truncated; export it again from FModel or copy the original file.");
        }

        if (checkOffset && count > 0 && (offset < 0 || offset >= fileBytes))
        {
            throw new InvalidDataException(
                $"Could not read '{fileName}': the {label} table offset ({offset}) lies outside the {fileBytes}-byte file. The file is probably truncated or corrupted; export it again from FModel or copy the original file.");
        }
    }

    /// <summary>
    /// Validates one name from the name map (or a name about to be written).
    /// </summary>
    public static string ValidateName(string? name, string what = "name")
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidDataException(
                $"Could not read the asset: {what} is empty. The name map is corrupt; Export the asset again from FModel or copy the original file.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new InvalidDataException(
                $"Could not read the asset: {what} is {name.Length} characters long, above the limit of {MaxNameLength}. The name map is corrupt or the name is too long; use a shorter name or Export the asset again from FModel.");
        }

        if (name.Contains('\0') || name.Contains('\uFFFD'))
        {
            throw new InvalidDataException(
                $"Could not read the asset: {what} contains invalid UTF-8 or control characters. The name map is corrupt; Export the asset again from FModel or copy the original file.");
        }

        return name;
    }

    public static void ValidateNames(IEnumerable<string?> names, string fileName = "asset")
    {
        var index = 0;
        foreach (var name in names)
        {
            try
            {
                ValidateName(name, $"name map entry #{index}");
            }
            catch (InvalidDataException exception)
            {
                var reason = exception.Message.StartsWith("Could not read the asset: ", StringComparison.Ordinal)
                    ? exception.Message["Could not read the asset: ".Length..]
                    : exception.Message;
                throw new InvalidDataException($"Could not read '{fileName}': {reason}", exception);
            }

            index++;
        }
    }

    /// <summary>
    /// Guards recursive tree building against pathological nesting.
    /// </summary>
    public static void ValidateDepth(int depth)
    {
        if (depth < 0)
        {
            throw new InvalidDataException($"Could not read the asset: property tree depth {depth} is negative. The tree builder received an invalid state.");
        }

        if (depth > MaxTreeDepth)
        {
            throw new InvalidDataException(
                $"Could not read the asset: the property tree is nested deeper than {MaxTreeDepth} levels. The asset is probably corrupted or unusually complex; open it in UAssetGUI or export it again from FModel.");
        }
    }

    /// <summary>
    /// Convenience guard for recursive tree builders that only have a property path: every nesting
    /// level adds at least one '/', so the slash count is a safe upper bound for the recursion depth.
    /// </summary>
    public static void ValidateDepthFromPath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        ValidateDepth(path.Count(c => c == '/'));
    }

    /// <summary>
    /// Resolves a relative child path and rejects rooted paths or '..' escapes outside the target folder.
    /// Batch imports and batch outputs use this to keep every written file inside their output root.
    /// </summary>
    public static string EnsureChildUnderRoot(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            throw new InvalidOperationException("Choose an output folder first; it cannot be empty.");
        }

        if (string.IsNullOrWhiteSpace(relative))
        {
            throw new InvalidOperationException("A relative file path is required. Nothing was written.");
        }

        // Treat both separators as separators on every platform so a Windows-style '..\x' path
        // cannot slip through as a plain file name on Linux.
        var relativeClean = relative.Trim().Replace('\\', Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(relativeClean) || relativeClean.Contains(':'))
        {
            throw new InvalidOperationException(
                $"Path '{relative}' is absolute or contains a drive/stream prefix. Use a relative path inside '{root}' so no file is written outside the target folder.");
        }

        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                       + Path.DirectorySeparatorChar;
        string full;
        try
        {
            full = Path.GetFullPath(Path.Combine(rootFull, relativeClean));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new InvalidOperationException(
                $"Path '{relative}' is not a valid relative file path. Use a simple relative name without '..' or invalid characters; nothing was written.", exception);
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(rootFull, comparison) || full.Length <= rootFull.Length)
        {
            throw new InvalidOperationException(
                $"Path '{relative}' escapes the target folder '{root}'. Use a relative path without '..' or a drive root; nothing was written outside the target folder.");
        }

        return full;
    }

    private static void ReadCustomVersions(byte[] bytes, ref int p, int legacy, string fileName)
    {
        var format = legacy > -3 ? 0 : legacy > -6 ? 1 : 2;
        if (format == 0)
        {
            throw new InvalidDataException(
                $"Could not read '{fileName}': this legacy custom-version format (version {legacy}) is not supported by the safety check. Convert or export the asset with a newer Unreal Engine version, or open it in UAssetGUI.");
        }

        var count = ReadInt32(bytes, ref p, fileName);
        if (count < 0 || count > MaxCustomVersions)
        {
            throw CorruptHeader(fileName, $"the header reports an unrealistic custom version count ({count})");
        }

        for (var i = 0; i < count; i++)
        {
            p += 16; // GUID
            RequireBytes(bytes, p, 0, fileName);
            p += 4; // version number
            if (format == 1)
            {
                p = SkipFString(bytes, p, fileName); // friendly name in Guids format
            }

            RequireBytes(bytes, p, 0, fileName);
        }
    }

    private static int SkipFString(byte[] bytes, int p, string fileName)
    {
        var length = ReadInt32(bytes, ref p, fileName);
        long byteCount;
        if (length >= 0)
        {
            if (length > 16_000_000)
            {
                throw CorruptHeader(fileName, $"a text field reports an unrealistic length ({length})");
            }

            byteCount = length;
        }
        else
        {
            var chars = -(long)length;
            if (chars > 8_000_000)
            {
                throw CorruptHeader(fileName, $"a text field reports an unrealistic length ({length})");
            }

            byteCount = chars * 2;
        }

        if (byteCount > int.MaxValue || p + byteCount > bytes.Length)
        {
            throw CorruptHeader(fileName, "a text field extends past the end of the file");
        }

        return p + (int)byteCount;
    }

    private static uint ReadUInt32(byte[] bytes, ref int p, string fileName)
    {
        RequireBytes(bytes, p, 4, fileName);
        var value = BitConverter.ToUInt32(bytes, p);
        p += 4;
        return value;
    }

    private static int ReadInt32(byte[] bytes, ref int p, string fileName)
    {
        if (p < 0 || p + 4 > bytes.Length)
        {
            throw CorruptHeader(fileName, "the package header ends before all summary fields are present");
        }

        var value = BitConverter.ToInt32(bytes, p);
        p += 4;
        return value;
    }

    private static void RequireBytes(byte[] bytes, int p, int count, string fileName)
    {
        if (p < 0 || p + count > bytes.Length)
        {
            throw CorruptHeader(fileName, "the package header ends before all summary fields are present");
        }
    }

    private static InvalidDataException CorruptHeader(string fileName, string reason)
    {
        return new InvalidDataException(
            $"Could not read '{fileName}': {reason}. The file is probably truncated or corrupted; export it again from FModel or copy the original file. If the file is unversioned, check the engine version and .usmap mappings.");
    }
}
