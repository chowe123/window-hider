using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace WindowHider
{
    public static class SettingsStore
    {
        public const string ConfigDirEnvVar = "WINDOWHIDER_CONFIG_DIR";

        public static string GetDefaultDirectory()
        {
            string overridden = Environment.GetEnvironmentVariable(ConfigDirEnvVar);
            if (!string.IsNullOrEmpty(overridden)) return Path.GetFullPath(overridden);
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindowHider");
        }

        public static string GetDefaultFilePath()
        {
            return Path.Combine(GetDefaultDirectory(), "settings.xml");
        }

        public static AppSettings Load(string path, out string error)
        {
            error = null;
            if (!File.Exists(path))
            {
                AppSettings fresh = new AppSettings();
                fresh.Sanitize();
                return fresh;
            }

            try
            {
                XmlSerializer serializer = new XmlSerializer(typeof(AppSettings));
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    AppSettings loaded = (AppSettings)serializer.Deserialize(stream);
                    if (loaded == null) loaded = new AppSettings();
                    loaded.Sanitize();
                    return loaded;
                }
            }
            catch (Exception ex)
            {
                if (!(ex is InvalidOperationException) && !(ex is XmlException) &&
                    !(ex is IOException) && !(ex is UnauthorizedAccessException))
                    throw;
                error = "The settings file could not be read (" + ex.Message + "). Default settings were loaded.";
                AppSettings fallback = new AppSettings();
                fallback.Sanitize();
                return fallback;
            }
        }

        public static void Save(string path, AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            settings.Sanitize();

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string tempPath = path + ".tmp";

            XmlSerializer serializer = new XmlSerializer(typeof(AppSettings));
            XmlWriterSettings xmlSettings = new XmlWriterSettings();
            xmlSettings.Indent = true;
            xmlSettings.Encoding = new UTF8Encoding(false);
            using (XmlWriter writer = XmlWriter.Create(tempPath, xmlSettings))
            {
                serializer.Serialize(writer, settings);
            }

            if (File.Exists(path))
            {
                try
                {
                    File.Replace(tempPath, path, null);
                    return;
                }
                catch (IOException)
                {
                    // Some file systems do not support File.Replace; fall through to copy.
                }
                catch (PlatformNotSupportedException)
                {
                }
                File.Copy(tempPath, path, true);
                File.Delete(tempPath);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }
    }
}
