namespace QwenDesktop;

internal static class SharedFileResolver
{
    public static string? Resolve(string projectRoot, string candidate)
    {
        var cleaned = CleanCandidate(candidate);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return null;
        }

        var roots = WorkspaceConfig.Load(projectRoot).Folders
            .Where(Directory.Exists)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (Uri.TryCreate(cleaned, UriKind.Absolute, out var fileUri) && fileUri.IsFile)
        {
            cleaned = fileUri.LocalPath;
        }

        if (Path.IsPathFullyQualified(cleaned))
        {
            return ResolveExistingPathInsideRoots(cleaned, roots);
        }

        var relative = cleaned
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            .TrimStart('.', Path.DirectorySeparatorChar);

        foreach (var root in roots)
        {
            var direct = ResolveExistingPathInsideRoots(Path.Combine(root, relative), [root]);
            if (direct is not null)
            {
                return direct;
            }
        }

        if (relative.Contains(Path.DirectorySeparatorChar))
        {
            return null;
        }

        foreach (var root in roots)
        {
            var match = FindByName(root, relative);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static string CleanCandidate(string value)
    {
        var cleaned = value.Trim().Trim('`', '\'', '"');
        var lineSuffix = System.Text.RegularExpressions.Regex.Match(cleaned, @"^(.*?):\d+(?::\d+)?$");
        if (lineSuffix.Success && !string.IsNullOrWhiteSpace(lineSuffix.Groups[1].Value))
        {
            cleaned = lineSuffix.Groups[1].Value;
        }

        return cleaned.Trim();
    }

    private static string? ResolveExistingPathInsideRoots(string candidate, IReadOnlyCollection<string> roots)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(candidate);
        }
        catch
        {
            return null;
        }

        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
        {
            return null;
        }

        return roots.Any(root => IsInsideRoot(fullPath, root)) ? fullPath : null;
    }

    private static bool IsInsideRoot(string candidate, string root)
    {
        var fullRoot = Path.GetFullPath(root)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullCandidate = Path.GetFullPath(candidate);
        return string.Equals(fullCandidate, fullRoot, StringComparison.OrdinalIgnoreCase) ||
               fullCandidate.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static string? FindByName(string root, string fileName)
    {
        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            try
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    if (string.Equals(Path.GetFileName(entry), fileName, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry;
                    }

                    if (Directory.Exists(entry) &&
                        (File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0)
                    {
                        pending.Push(entry);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Skip folders that cannot be inspected.
            }
            catch (IOException)
            {
                // Skip folders that disappear or become unavailable during the search.
            }
        }

        return null;
    }
}
