using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using DaggerfallWorkshop.Game.Utility.ModSupport;
using UnityEngine;

namespace DaggerfallWorkshop.Game.Utility
{
    public enum ProjectNRequiredModKind
    {
        ExpandedTextures,
        RmbResourcePack,
    }

    /// <summary>
    /// Detects and imports the two third-party asset mods ProjectN needs but
    /// does not redistribute in release builds.
    /// </summary>
    public static class ProjectNRequiredMods
    {
        public const string ExpandedTexturesTitle = "Daggerfall Expanded Textures";
        public const string RmbResourcePackTitle = "RMB Resource Pack";
        public const string ExpandedTexturesVersion = "1.3+";
        public const string RmbResourcePackVersion = "0.3.1";
        public const string ExpandedTexturesUrl = "https://www.nexusmods.com/daggerfallunity/mods/307?tab=files&file_id=7541";
        public const string RmbResourcePackUrl = "https://www.nexusmods.com/daggerfallunity/mods/528?tab=files&file_id=8167";

        const string expandedTexturesFileName = "daggerfall expanded textures.dfmod";
        const string rmbResourcePackFileName = "rmb resource pack.dfmod";
        const string expandedTexturesNormalized = "daggerfallexpandedtextures";
        const string rmbResourcePackNormalized = "rmbresourcepack";

        static readonly Dictionary<string, string> modTitleCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string ModDirectory
        {
            get
            {
                ModManager modManager = ModManager.Instance;
                if (modManager != null && !string.IsNullOrEmpty(modManager.ModDirectory))
                    return modManager.ModDirectory;
                return Path.Combine(Application.streamingAssetsPath, "Mods");
            }
        }

        public static string GetTitle(ProjectNRequiredModKind kind)
        {
            return kind == ProjectNRequiredModKind.ExpandedTextures ? ExpandedTexturesTitle : RmbResourcePackTitle;
        }

        public static string GetDownloadUrl(ProjectNRequiredModKind kind)
        {
            return kind == ProjectNRequiredModKind.ExpandedTextures ? ExpandedTexturesUrl : RmbResourcePackUrl;
        }

        public static string GetVersion(ProjectNRequiredModKind kind)
        {
            return kind == ProjectNRequiredModKind.ExpandedTextures ? ExpandedTexturesVersion : RmbResourcePackVersion;
        }

        public static string GetCanonicalFileName(ProjectNRequiredModKind kind)
        {
            return kind == ProjectNRequiredModKind.ExpandedTextures ? expandedTexturesFileName : rmbResourcePackFileName;
        }

        public static bool AreAllInstalled()
        {
            return IsInstalled(ProjectNRequiredModKind.ExpandedTextures) &&
                   IsInstalled(ProjectNRequiredModKind.RmbResourcePack);
        }

        public static bool IsInstalled(ProjectNRequiredModKind kind)
        {
            ModManager modManager = ModManager.Instance;
            HashSet<string> loadedModFileNames = null;
            if (modManager != null)
            {
                try
                {
                    foreach (Mod mod in modManager.Mods)
                    {
                        if (mod != null && string.Equals(mod.Title, GetTitle(kind), StringComparison.OrdinalIgnoreCase))
                            return true;
                    }

                    loadedModFileNames = new HashSet<string>(modManager.GetAllModFileNames(), StringComparer.OrdinalIgnoreCase);
                }
                catch
                {
                    // Mod manager may still be initializing; fall back to filesystem checks.
                }
            }

            string modDirectory = ModDirectory;
            string canonicalPath = Path.Combine(modDirectory, GetCanonicalFileName(kind));
            if (File.Exists(canonicalPath))
                return true;

            if (!Directory.Exists(modDirectory))
                return false;

            try
            {
                foreach (string filePath in Directory.GetFiles(modDirectory, "*.dfmod", SearchOption.AllDirectories))
                {
                    string fileName = Path.GetFileNameWithoutExtension(filePath);
                    if (loadedModFileNames != null && loadedModFileNames.Contains(fileName))
                        continue;
                    if (FileMatchesKind(filePath, kind))
                        return true;
                }
            }
            catch
            {
                // Treat an unreadable folder as not installed.
            }

            return false;
        }

        public static bool TryImportModFile(string sourcePath, ProjectNRequiredModKind kind, out string error)
        {
            error = null;

            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                error = "The selected file could not be found.";
                return false;
            }

            string extension = Path.GetExtension(sourcePath);
            if (string.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase))
            {
                string extractedPath;
                if (!TryExtractModFromZip(sourcePath, kind, out extractedPath, out error))
                    return false;

                try
                {
                    return ImportModFromPath(extractedPath, kind, out error);
                }
                finally
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(extractedPath) && File.Exists(extractedPath))
                            File.Delete(extractedPath);
                    }
                    catch
                    {
                        // Best-effort temporary cleanup.
                    }
                }
            }

            if (!string.Equals(extension, ".dfmod", StringComparison.OrdinalIgnoreCase))
            {
                error = "Please select a .dfmod or .zip file.";
                return false;
            }

            return ImportModFromPath(sourcePath, kind, out error);
        }

        static bool ImportModFromPath(string sourcePath, ProjectNRequiredModKind kind, out string error)
        {
            error = null;

            ProjectNRequiredModKind detectedKind;
            if (!TryIdentifyModFile(sourcePath, out detectedKind) || detectedKind != kind)
            {
                error = "That file is not " + GetTitle(kind) + ". Please select the matching downloaded file.";
                return false;
            }

            try
            {
                string modDirectory = ModDirectory;
                Directory.CreateDirectory(modDirectory);

                string destinationPath = Path.Combine(modDirectory, GetCanonicalFileName(kind));
                if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destinationPath), StringComparison.OrdinalIgnoreCase))
                    return true;

                bool sameDirectory = string.Equals(
                    Path.GetFullPath(Path.GetDirectoryName(sourcePath)),
                    Path.GetFullPath(modDirectory),
                    StringComparison.OrdinalIgnoreCase);

                if (File.Exists(destinationPath))
                    File.Delete(destinationPath);

                if (sameDirectory)
                    File.Move(sourcePath, destinationPath);
                else
                    File.Copy(sourcePath, destinationPath, true);

                modTitleCache.Remove(destinationPath);
                modTitleCache[destinationPath] = GetTitle(kind);
                return true;
            }
            catch (Exception ex)
            {
                error = "Could not import the selected file: " + ex.Message;
                return false;
            }
        }

        static bool TryExtractModFromZip(string zipPath, ProjectNRequiredModKind kind, out string extractedPath, out string error)
        {
            extractedPath = null;
            error = null;

            try
            {
                using (FileStream stream = File.OpenRead(zipPath))
                using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name) ||
                            !entry.Name.EndsWith(".dfmod", StringComparison.OrdinalIgnoreCase))
                            continue;

                        string tempDirectory = Path.Combine(Path.GetTempPath(), "ProjectNModImport");
                        Directory.CreateDirectory(tempDirectory);
                        string tempPath = Path.Combine(tempDirectory, Path.GetFileName(entry.Name));

                        try
                        {
                            using (Stream input = entry.Open())
                            using (FileStream output = File.Create(tempPath))
                                input.CopyTo(output);

                            ProjectNRequiredModKind detectedKind;
                            if (TryIdentifyModFile(tempPath, out detectedKind) && detectedKind == kind)
                            {
                                extractedPath = tempPath;
                                return true;
                            }
                        }
                        finally
                        {
                            if (extractedPath == null)
                            {
                                try
                                {
                                    if (File.Exists(tempPath))
                                        File.Delete(tempPath);
                                }
                                catch
                                {
                                    // Best-effort temporary cleanup.
                                }
                            }
                        }
                    }
                }

                error = "The zip file does not contain " + GetTitle(kind) + " (.dfmod).";
                return false;
            }
            catch (Exception ex)
            {
                error = "Could not open the zip file: " + ex.Message;
                return false;
            }
        }

        static bool FileMatchesKind(string filePath, ProjectNRequiredModKind kind)
        {
            string fileName = Path.GetFileNameWithoutExtension(filePath);
            string normalized = Normalize(fileName);
            if (kind == ProjectNRequiredModKind.ExpandedTextures)
            {
                if (normalized.Contains(expandedTexturesNormalized) || normalized == "det")
                    return true;
            }
            else
            {
                if (normalized.Contains(rmbResourcePackNormalized))
                    return true;
            }

            string title = ReadModTitle(filePath);
            return !string.IsNullOrEmpty(title) &&
                   string.Equals(title, GetTitle(kind), StringComparison.OrdinalIgnoreCase);
        }

        static bool TryIdentifyModFile(string filePath, out ProjectNRequiredModKind kind)
        {
            kind = ProjectNRequiredModKind.ExpandedTextures;

            string title = ReadModTitle(filePath);
            if (!string.IsNullOrEmpty(title))
            {
                if (string.Equals(title, ExpandedTexturesTitle, StringComparison.OrdinalIgnoreCase))
                {
                    kind = ProjectNRequiredModKind.ExpandedTextures;
                    return true;
                }
                if (string.Equals(title, RmbResourcePackTitle, StringComparison.OrdinalIgnoreCase))
                {
                    kind = ProjectNRequiredModKind.RmbResourcePack;
                    return true;
                }
                return false;
            }

            // Fallback for unusual bundles where the manifest cannot be read.
            string normalized = Normalize(Path.GetFileNameWithoutExtension(filePath));
            if (normalized.Contains(expandedTexturesNormalized) || normalized == "det")
            {
                kind = ProjectNRequiredModKind.ExpandedTextures;
                return true;
            }
            if (normalized.Contains(rmbResourcePackNormalized))
            {
                kind = ProjectNRequiredModKind.RmbResourcePack;
                return true;
            }

            return false;
        }

        static string ReadModTitle(string filePath)
        {
            string cachedTitle;
            if (modTitleCache.TryGetValue(filePath, out cachedTitle))
                return cachedTitle;

            AssetBundle bundle = null;
            try
            {
                bundle = AssetBundle.LoadFromFile(filePath);
                if (bundle == null)
                    return null;

                string[] assetNames = bundle.GetAllAssetNames();
                for (int i = 0; i < assetNames.Length; i++)
                {
                    if (!assetNames[i].EndsWith(".dfmod.json", StringComparison.OrdinalIgnoreCase))
                        continue;

                    TextAsset manifest = bundle.LoadAsset<TextAsset>(assetNames[i]);
                    if (manifest == null || string.IsNullOrEmpty(manifest.text))
                        continue;

                    Match match = Regex.Match(manifest.text, "\"ModTitle\"\\s*:\\s*\"([^\"]+)\"");
                    if (match.Success)
                    {
                        string title = match.Groups[1].Value;
                        modTitleCache[filePath] = title;
                        return title;
                    }
                }
            }
            catch
            {
                // Not a readable bundle; caller can fall back to filename matching.
            }
            finally
            {
                if (bundle != null)
                    bundle.Unload(true);
            }

            return null;
        }

        static string Normalize(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;

            System.Text.StringBuilder builder = new System.Text.StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsLetterOrDigit(c))
                    builder.Append(char.ToLowerInvariant(c));
            }
            return builder.ToString();
        }
    }
}
