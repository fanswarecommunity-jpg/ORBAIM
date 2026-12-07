using System.Text;
using System.Text.Json;
using ORBAIM.Configuration.Adapters.RobloxRivals;
using ORBAIM.Configuration.Import;
using ORBAIM.Configuration.Parsing;

namespace ORBAIM.Configuration.Comparison
{
    public enum DiffStatus
    {
        Added,
        Removed,
        Modified,
        Identical
    }

    public sealed record ConfigFieldDiff(
        string Key,
        string Category,
        DiffStatus Status,
        string? LeftValue,
        string? RightValue,
        bool IsUnknownKey);

    public sealed record ConfigComparisonReport(
        int AddedCount,
        int RemovedCount,
        int ModifiedCount,
        int IdenticalCount,
        int UnknownCount,
        IReadOnlyList<ConfigFieldDiff> Diffs);

    public static class ConfigComparator
    {
        public static ConfigComparisonReport Compare(
            IReadOnlyList<AnalyzedConfigField> left,
            IReadOnlyList<AnalyzedConfigField> right)
        {
            var leftMap = left.ToDictionary(f => f.Key, f => f, StringComparer.Ordinal);
            var rightMap = right.ToDictionary(f => f.Key, f => f, StringComparer.Ordinal);
            var allKeys = leftMap.Keys.Union(rightMap.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal);

            var diffs = new List<ConfigFieldDiff>();
            int added = 0, removed = 0, modified = 0, identical = 0, unknown = 0;

            foreach (string key in allKeys)
            {
                bool hasLeft = leftMap.TryGetValue(key, out var l);
                bool hasRight = rightMap.TryGetValue(key, out var r);

                if (!hasLeft && hasRight)
                {
                    added++;
                    if (!r!.IsKnownField) unknown++;
                    diffs.Add(new ConfigFieldDiff(key, r.Category, DiffStatus.Added, null, r.DisplayValue, !r.IsKnownField));
                }
                else if (hasLeft && !hasRight)
                {
                    removed++;
                    if (!l!.IsKnownField) unknown++;
                    diffs.Add(new ConfigFieldDiff(key, l.Category, DiffStatus.Removed, l.DisplayValue, null, !l.IsKnownField));
                }
                else if (hasLeft && hasRight)
                {
                    bool same = string.Equals(l!.DisplayValue, r!.DisplayValue, StringComparison.Ordinal);
                    if (same) identical++;
                    else modified++;
                    if (!l.IsKnownField || !r.IsKnownField) unknown++;
                    diffs.Add(new ConfigFieldDiff(key, l.Category, same ? DiffStatus.Identical : DiffStatus.Modified,
                        l.DisplayValue, r.DisplayValue, !l.IsKnownField));
                }
            }

            return new ConfigComparisonReport(added, removed, modified, identical, unknown, diffs);
        }
    }
}

namespace ORBAIM.Configuration.Export
{
    public static class ConfigExporter
    {
        public static void ExportOriginalUnchanged(ImportedConfigFile original, string destinationPath, bool confirmOverwrite)
        {
            EnsureOverwriteAllowed(destinationPath, confirmOverwrite);
            File.WriteAllBytes(destinationPath, original.RawBytes);
        }

        public static string BuildDecodedTupleJson(IReadOnlyList<ParsedConfigEntry> entries)
        {
            var pairs = entries.Select(e => new object?[] { e.Key, e.RawValue }).ToList();
            return JsonSerializer.Serialize(pairs, new JsonSerializerOptions { WriteIndented = true });
        }

        public static string EncodeRobloxRivals(IReadOnlyList<ParsedConfigEntry> entries)
        {
            var pairs = entries.Select(e => new object?[] { e.Key, e.RawValue }).ToList();
            string compactJson = JsonSerializer.Serialize(pairs);
            char[] encoded = new char[compactJson.Length];
            for (int i = 0; i < compactJson.Length; i++)
                encoded[compactJson.Length - 1 - i] = (char)(compactJson[i] + 1);
            return new string(encoded);
        }

        public static string BuildNormalizedJson(IReadOnlyList<AnalyzedConfigField> fields)
        {
            var payload = new
            {
                exportedAtUtc = DateTime.UtcNow.ToString("O"),
                totalFields = fields.Count,
                fields = fields.Select(f => new
                {
                    f.Index,
                    f.Key,
                    f.Category,
                    value = f.RawValue,
                    type = f.ValueType.ToString(),
                    confidence = f.Confidence.ToString(),
                    f.IsKnownField,
                    f.Description
                })
            };
            return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        }

        public static string BuildReadableTxtReport(string profileName, IReadOnlyList<AnalyzedConfigField> fields)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"ORBAIM Configuration Report — {profileName}");
            sb.AppendLine($"Generated: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            sb.AppendLine($"Total Fields: {fields.Count}");
            sb.AppendLine(new string('=', 60));

            foreach (var group in fields.GroupBy(f => f.Category))
            {
                sb.AppendLine();
                sb.AppendLine($"[{group.Key}]");
                foreach (var f in group)
                {
                    sb.AppendLine($"  - {f.Key}: {f.InterpretedValue} ({f.ValueType}, {f.Confidence})");
                }
            }
            return sb.ToString();
        }

        private static void EnsureOverwriteAllowed(string path, bool confirmOverwrite)
        {
            if (File.Exists(path) && !confirmOverwrite)
                throw new IOException($"Destination file '{path}' already exists and overwrite confirmation was not granted.");
        }
    }
}
