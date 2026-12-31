using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Emberstep
{
    /// <summary>Saved progress for an in-flight seven-night siege run.</summary>
    [Serializable]
    public class SiegeProgress
    {
        public int version = 1;
        public int day = 1;              // the morning to continue from, 1 to 7
        public float health = 100f;
        public int flasks = 3;
        public float ember;
        public int weapon;               // index in Armory.All
        public int demonsSlain;
        public float secondsPlayed;
        public string[] blessings = Array.Empty<string>();
    }

    /// <summary>
    /// Stores the siege run and best night count locally as JSON under Application.persistentDataPath.
    /// Uses atomic temp-file writes, clamps loaded values back into range, and never touches cloud
    /// services or stores anything identifying the player.
    /// </summary>
    public static class SiegeSave
    {
        const int CurrentVersion = 1;
        const string RunFileName = "siege_run.json";
        const string RecordFileName = "siege_record.json";

        [Serializable]
        class RawProgress
        {
            public int version = -1;
            public int day = int.MinValue;
            public float health = 100f;
            public int flasks = 3;
            public float ember;
            public int weapon;
            public int demonsSlain;
            public float secondsPlayed;
            public string[] blessings;
        }

        [Serializable]
        class RecordData
        {
            public int version = CurrentVersion;
            public int bestNight;
        }

        static bool _bestNightLoaded;
        static int _bestNight;

        static string RunPath => Path.Combine(Application.persistentDataPath, RunFileName);
        static string RecordPath => Path.Combine(Application.persistentDataPath, RecordFileName);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _bestNightLoaded = false;
            _bestNight = 0;
        }

        /// <summary>True when a valid, readable run save is currently on disk.</summary>
        public static bool HasRun => File.Exists(RunPath) && TryLoad(out _);

        /// <summary>Highest night survived on this device. Survives Clear().</summary>
        public static int BestNight
        {
            get
            {
                EnsureBestNightLoaded();
                return _bestNight;
            }
        }

        /// <summary>Saves a sanitized copy of the run progress atomically.</summary>
        public static void Save(SiegeProgress progress)
        {
            if (progress == null) return;
            SiegeProgress clean = Sanitize(progress);
            string json = JsonUtility.ToJson(clean, true);
            WriteAtomic(RunPath, json);
        }

        /// <summary>
        /// Reads and validates the saved run. Returns false without throwing if the file is missing,
        /// damaged, empty, or written by a newer version.
        /// </summary>
        public static bool TryLoad(out SiegeProgress progress)
        {
            progress = null;
            try
            {
                string path = RunPath;
                if (!File.Exists(path)) return false;

                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return false;

                RawProgress raw = JsonUtility.FromJson<RawProgress>(json);
                if (raw == null) return false;
                if (raw.version < 1 || raw.version > CurrentVersion) return false;
                if (raw.day == int.MinValue) return false;

                progress = Sanitize(new SiegeProgress
                {
                    version = raw.version,
                    day = raw.day,
                    health = raw.health,
                    flasks = raw.flasks,
                    ember = raw.ember,
                    weapon = raw.weapon,
                    demonsSlain = raw.demonsSlain,
                    secondsPlayed = raw.secondsPlayed,
                    blessings = raw.blessings
                });
                return true;
            }
            catch
            {
                progress = null;
                return false;
            }
        }

        /// <summary>Deletes the saved run while preserving BestNight.</summary>
        public static void Clear()
        {
            try
            {
                string path = RunPath;
                if (File.Exists(path)) File.Delete(path);
                string tmp = path + ".tmp";
                if (File.Exists(tmp)) File.Delete(tmp);
            }
            catch
            {
                // Keep Clear safe even if the file is temporarily locked.
            }
        }

        /// <summary>Updates the saved personal best if nightsSurvived beats it.</summary>
        public static void RecordNight(int nightsSurvived)
        {
            EnsureBestNightLoaded();
            int clamped = Mathf.Max(0, nightsSurvived);
            if (clamped <= _bestNight) return;

            _bestNight = clamped;
            RecordData record = new RecordData
            {
                version = CurrentVersion,
                bestNight = _bestNight
            };
            WriteAtomic(RecordPath, JsonUtility.ToJson(record, true));
        }

        static SiegeProgress Sanitize(SiegeProgress src)
        {
            int maxWeapon = (Armory.All != null && Armory.All.Length > 0) ? Armory.All.Length - 1 : 0;

            float health = IsFinite(src.health) ? Mathf.Clamp(src.health, 0f, 1000f) : 100f;
            float ember = IsFinite(src.ember) ? Mathf.Max(0f, src.ember) : 0f;
            float secondsPlayed = IsFinite(src.secondsPlayed) ? Mathf.Max(0f, src.secondsPlayed) : 0f;

            string[] cleanBlessings = Array.Empty<string>();
            if (src.blessings != null && src.blessings.Length > 0)
            {
                var list = new List<string>(src.blessings.Length);
                for (int i = 0; i < src.blessings.Length; i++)
                {
                    if (!string.IsNullOrEmpty(src.blessings[i])) list.Add(src.blessings[i]);
                }
                cleanBlessings = list.Count > 0 ? list.ToArray() : Array.Empty<string>();
            }

            return new SiegeProgress
            {
                version = CurrentVersion,
                day = Mathf.Clamp(src.day, 1, 7),
                health = health,
                flasks = Mathf.Clamp(src.flasks, 0, 99),
                ember = ember,
                weapon = Mathf.Clamp(src.weapon, 0, maxWeapon),
                demonsSlain = Mathf.Max(0, src.demonsSlain),
                secondsPlayed = secondsPlayed,
                blessings = cleanBlessings
            };
        }

        static void EnsureBestNightLoaded()
        {
            if (_bestNightLoaded) return;
            _bestNightLoaded = true;
            _bestNight = 0;

            try
            {
                string path = RecordPath;
                if (!File.Exists(path)) return;

                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return;

                RecordData data = JsonUtility.FromJson<RecordData>(json);
                if (data == null || data.version < 1 || data.version > CurrentVersion) return;
                _bestNight = Mathf.Max(0, data.bestNight);
            }
            catch
            {
                _bestNight = 0;
            }
        }

        static void WriteAtomic(string targetPath, string contents)
        {
            string tmpPath = targetPath + ".tmp";
            try
            {
                string dir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                byte[] bytes = Encoding.UTF8.GetBytes(contents);
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tmpPath, targetPath, null);
                    }
                    catch
                    {
                        File.Delete(targetPath);
                        File.Move(tmpPath, targetPath);
                    }
                }
                else
                {
                    File.Move(tmpPath, targetPath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tmpPath)) File.Delete(tmpPath);
                }
                catch
                {
                    // Ignore cleanup errors.
                }
            }
        }

        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
