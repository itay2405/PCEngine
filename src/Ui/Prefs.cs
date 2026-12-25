using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PCEngine
{
    /// <summary>What the user set, kept in settings.json next to the saved games.</summary>
    public sealed class Prefs
    {
        public string Theme { get; set; } = "Crimson"; /// <summary>Colours the user changed in the theme: name, #RRGGBB.</summary>
        public Dictionary<string, string> Colours { get; set; } = new(); public string Font { get; set; } = ""; public double CodeSize { get; set; } = 12.5; public double Scale { get; set; } = 1; public bool Roomy { get; set; }
        /// <summary>Keys the user changed: command, keys. Everything else follows the chosen set.</summary>
        public Dictionary<string, string> Keys { get; set; } = new(); public string KeySet { get; set; } = "PCEngine";
        public bool Updates { get; set; } = true; public bool Reattach { get; set; } = true; public string LastLayout { get; set; } = "Find"; public double[] Window { get; set; } public bool Large { get; set; } public List<string> Recent { get; set; } = new();

        static Prefs now; public static Prefs Now => now ??= Load(); static string At => Path.Combine(Log.Folder, "settings.json"); static readonly JsonSerializerOptions how = new() { WriteIndented = true };
        static Prefs Load()
        {
            try { if (File.Exists(At)) return Fit(JsonSerializer.Deserialize<Prefs>(File.ReadAllText(At)) ?? new()); }
            catch (JsonException e) { Log.Write("settings unreadable: " + e.Message); try { File.Copy(At, At + ".unreadable", true); } catch (IOException) { } }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("settings: " + e.Message); } return new();
        }
        /// <summary>The file can be edited by hand: what makes no sense goes back to normal.</summary>
        static Prefs Fit(Prefs p) { p.Colours ??= new(); p.Keys ??= new(); p.Recent ??= new(); p.Font ??= ""; p.CodeSize = double.IsFinite(p.CodeSize) ? Math.Clamp(p.CodeSize, 9, 22) : 12.5; p.Scale = double.IsFinite(p.Scale) ? Math.Clamp(p.Scale, 0.8, 1.6) : 1; if (p.Window?.Length != 4) p.Window = null; return p; }
        public void Save()
        {
            try { Disk.Save(At, JsonSerializer.Serialize(this, how)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("settings not saved: " + e.Message); }
        }
        /// <summary>For tests: reads the file again.</summary>
        internal static void Forget() => now = null;
    }
}
