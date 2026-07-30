using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace IiqWorksToolbox
{
    internal sealed class ToolboxUserSettings
    {
        public string SimRoot { get; set; }
        public string SimInstallRoot { get; set; }
        public string EngineConfigPath { get; set; }
        public string ActivatorPath { get; set; }
        public string RepositoryRoot { get; set; }
        public string CockpitServicePath { get; set; }
        public string SelectedSimVersion { get; set; }

        internal static ToolboxUserSettings Load(string localAppData)
        {
            var path = GetSettingsPath(localAppData);
            return LoadFromPath(path);
        }

        internal static ToolboxUserSettings LoadFromPath(string path)
        {
            if (!File.Exists(path))
            {
                return new ToolboxUserSettings();
            }

            try
            {
                var serializer = new JavaScriptSerializer();
                return serializer.Deserialize<ToolboxUserSettings>(
                        File.ReadAllText(path, Encoding.UTF8))
                    ?? new ToolboxUserSettings();
            }
            catch
            {
                return new ToolboxUserSettings();
            }
        }

        internal static string GetSettingsPath(string localAppData)
        {
            var overridden = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_SETTINGS_PATH");
            if (!string.IsNullOrWhiteSpace(overridden))
            {
                return Path.GetFullPath(overridden);
            }

            return Path.Combine(
                localAppData,
                "KUKA",
                "iiQWorks Plugin Toolbox",
                "settings.json");
        }

        internal void Save(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var serializer = new JavaScriptSerializer();
            var payload = serializer.Serialize(this);
            var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temporary, payload, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Replace(temporary, path, null);
            }
            else
            {
                File.Move(temporary, path);
            }
        }

        internal static string Normalize(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? null
                : Path.GetFullPath(
                    Environment.ExpandEnvironmentVariables(value.Trim()));
        }
    }
}
