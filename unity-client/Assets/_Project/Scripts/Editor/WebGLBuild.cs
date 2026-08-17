using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PokemonPicnic.Editor
{
    public static class WebGLBuild
    {
        private const string ScenePath = "Assets/test2.unity";
        private const string MenuPath = "PokemonPicnic/Build WebGL";

        [MenuItem(MenuPath)]
        public static void Build()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string sceneFile = Path.Combine(projectRoot, ScenePath);
            string outputRoot = Path.Combine(projectRoot, "Builds", "PokemonPicnic");
            string webHostRoot = Path.GetFullPath(Path.Combine(projectRoot, "..", "web-host"));

            if (!File.Exists(sceneFile))
                throw new BuildFailedException($"WebGL scene not found: {sceneFile}");

            if (Directory.Exists(outputRoot))
                Directory.Delete(outputRoot, true);

            PlayerSettings.companyName = "PokemonPicnic";
            PlayerSettings.productName = "PokemonPicnic";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;

            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                throw new BuildFailedException("Unable to switch the active build target to WebGL.");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputRoot,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            });

            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"WebGL build failed: {report.summary.result}");

            string publishedBuildDirectory = Path.Combine(webHostRoot, "Build");
            ReplaceDirectory(Path.Combine(outputRoot, "Build"), publishedBuildDirectory);
            ReplaceOptionalDirectory(
                Path.Combine(outputRoot, "StreamingAssets"),
                Path.Combine(webHostRoot, "StreamingAssets"));

            string buildVersion = ComputeDirectoryFingerprint(publishedBuildDirectory);
            File.WriteAllText(
                Path.Combine(webHostRoot, "build-version.json"),
                $"{{\"version\":\"{buildVersion}\"}}\n",
                new UTF8Encoding(false));

            Debug.Log($"[WebGLBuild] Published to {webHostRoot} ({report.summary.totalSize} bytes, version {buildVersion}).");
        }

        private static void ReplaceOptionalDirectory(string source, string destination)
        {
            if (Directory.Exists(destination))
                Directory.Delete(destination, true);
            if (Directory.Exists(source))
                CopyDirectory(source, destination);
        }

        private static void ReplaceDirectory(string source, string destination)
        {
            if (!Directory.Exists(source))
                throw new BuildFailedException($"Expected build directory not found: {source}");
            if (Directory.Exists(destination))
                Directory.Delete(destination, true);
            CopyDirectory(source, destination);
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            foreach (string directory in Directory.GetDirectories(source))
                CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        private static string ComputeDirectoryFingerprint(string directory)
        {
            string[] files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.Ordinal);
            var manifest = new StringBuilder();
            foreach (string file in files)
            {
                string relativePath = file.Substring(directory.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    .Replace('\\', '/');
                using (var fileHasher = SHA256.Create())
                using (var stream = File.OpenRead(file))
                {
                    manifest.Append(relativePath)
                        .Append(':')
                        .Append(ToHex(fileHasher.ComputeHash(stream)))
                        .Append('\n');
                }
            }

            using (var manifestHasher = SHA256.Create())
            {
                string fingerprint = ToHex(manifestHasher.ComputeHash(Encoding.UTF8.GetBytes(manifest.ToString())));
                return fingerprint.Substring(0, 16);
            }
        }

        private static string ToHex(byte[] bytes)
        {
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }
    }
}
