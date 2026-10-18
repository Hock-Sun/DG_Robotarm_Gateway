using System;
using System.IO;
using ArmSimulator.Models;
using Newtonsoft.Json;

namespace ArmSimulator.Services
{
    /// <summary>
    /// 配置加载/保存（&lt;EXE_DIR&gt;/data/config.json，原子写）
    /// </summary>
    public static class ConfigStore
    {
        public static string DataDir => Path.Combine(AppContext.BaseDirectory, "data");
        public static string ConfigPath => Path.Combine(DataDir, "config.json");

        public static SimulatorConfig Load()
        {
            try
            {
                if (!Directory.Exists(DataDir)) Directory.CreateDirectory(DataDir);
                if (!File.Exists(ConfigPath)) return new SimulatorConfig();
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonConvert.DeserializeObject<SimulatorConfig>(json);
                return cfg ?? new SimulatorConfig();
            }
            catch
            {
                return new SimulatorConfig();
            }
        }

        public static bool Save(SimulatorConfig config)
        {
            try
            {
                if (!Directory.Exists(DataDir))
                    Directory.CreateDirectory(DataDir);

                var json = JsonConvert.SerializeObject(config, Formatting.Indented);
                var tmp = ConfigPath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(ConfigPath))
                    File.Replace(tmp, ConfigPath, null);
                else
                    File.Move(tmp, ConfigPath);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
