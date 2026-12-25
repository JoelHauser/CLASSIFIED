using System;
using System.Collections.Generic;
using EFT;
using EFT.Quests;
using SPTushonka.Reflection.Il2Cpp;

namespace CLASSIFIED
{
    /// <summary>
    /// The raid that is loading, as far as the terminal's words go: the map, the time of day, the
    /// season, the tasks to do there and, once the game has it, the weather. Read once from what
    /// the player already picked; nothing is asked of the server. The map and the tasks are only
    /// named with Show Map Name on: off, it says no more than that there is work to do there.
    /// </summary>
    internal static class RaidBrief
    {
        private enum Light
        {
            Unknown,
            Night,
            Dawn,
            Day,
            Dusk
        }

        /// <summary>The game's map ids, as the terminal's own lines name them (see Lore).</summary>
        private static readonly Dictionary<string, string> MapNames = new Dictionary<string, string>
        {
            { "bigmap", "CUSTOMS" },
            { "factory4", "FACTORY" },
            { "woods", "WOODS" },
            { "shoreline", "SHORELINE" },
            { "interchange", "INTERCHANGE" },
            { "rezervbase", "RESERVE" },
            { "lighthouse", "LIGHTHOUSE" },
            { "tarkovstreets", "STREETS" },
            { "laboratory", "THE LAB" },
            { "laboratory_dark", "THE LAB" },
            { "sandbox", "GROUND ZERO" }
        };

        /// <summary>Maps with no sky over the player: no season, no weather.</summary>
        private static readonly HashSet<string> Indoors = new HashSet<string> { "factory4", "laboratory", "laboratory_dark", "labyrinth" };

        /// <summary>Maps whose clock is not the one the map screen shows.</summary>
        private static readonly HashSet<string> NoClock = new HashSet<string> { "factory4", "laboratory", "laboratory_dark", "labyrinth", "terminal", "icebreaker" };

        /// <summary>Versions of one place under more than one id: a task for one can be done in any.</summary>
        private static readonly string[][] SamePlace =
        {
            new[] { "55f2d3fd4bdc2d5f408b4567", "59fc81d786f774390775787e" },
            new[] { "653e6760052c01c1c805532f", "65b8d6f5cdde2479cb2a3125", "68236e8153654e8c1200798a" },
            new[] { "5b0fc42d86f7744a585f9105", "6a294a5b5eb5f9a1700417b7" }
        };

        private static bool _known;
        private static string _map;
        private static string _name;
        private static bool _indoors;
        private static Light _light;
        private static string _clock;
        private static string _season;
        private static string _weather;
        private static readonly List<string> Tasks = new List<string>();
        private static int _taskCount;

        /// <summary>A real raid is loading and what it is has been read.</summary>
        internal static bool Live =>
            _known && StartupTracker.Active && !StartupTracker.Preview && StartupTracker.Kind == RunKind.Deploy;

        /// <summary>The map this raid is on, as Lore names it; null unless it may be named and Lore knows it.</summary>
        internal static string Destination => Live && ClassifiedPlugin.ShowMapName.Value ? _map : null;

        /// <summary>Reads the raid being loaded. Whatever cannot be read is simply not mentioned.</summary>
        internal static void Read(RaidSettings raid, IEftSession session)
        {
            _known = false;
            _map = _name = _clock = _season = _weather = null;
            _light = Light.Unknown;
            Tasks.Clear();
            _taskCount = 0;
            try
            {
                var location = raid?.SelectedLocation;
                string id = location?.Id;
                string key = LoadHistory.MapKey(id);
                if (key == null)
                {
                    return;
                }
                MapNames.TryGetValue(key, out _map);
                _name = _map ?? location.LocalizedName?.ToUpperInvariant();
                _indoors = Indoors.Contains(key);
                if (key == "factory4")
                {
                    _light = id.EndsWith("_night", StringComparison.OrdinalIgnoreCase) ? Light.Night : Light.Day;
                }
                if (session != null)
                {
                    if (!NoClock.Contains(key))
                    {
                        ReadClock(session.GetCurrentLocationTime.ToManaged(), raid.SelectedDateTime == JsonType.EDateTime.PAST);
                    }
                    if (!_indoors && key != "icebreaker")
                    {
                        // (A ship has no trees to speak of.)
                        _season = session.Season.ToString();
                    }
                    if (!raid.IsScav)
                    {
                        ReadTasks(session.Profile, location._Id);
                    }
                }
                _known = true;
            }
            catch (Exception e)
            {
                // Words only: the raid loads the same without them.
                ClassifiedPlugin.Logger.LogDebug("Raid briefing: " + e.Message);
            }
        }

        private static void ReadClock(DateTime time, bool otherHalf)
        {
            if (otherHalf)
            {
                time = time.AddHours(-12);
            }
            // The raid's clock runs seven times fast and the load takes about a minute.
            time = time.AddMinutes(7);
            int hour = time.Hour;
            _light = hour < 5 || hour >= 22 ? Light.Night : hour < 7 ? Light.Dawn : hour < 20 ? Light.Day : Light.Dusk;
            time = time.AddMinutes(15);
            _clock = $"{time.Hour:00}:{(time.Minute < 30 ? "00" : "30")}";
        }

        private static void ReadTasks(Profile profile, string locationId)
        {
            if (profile?.QuestsData == null || string.IsNullOrEmpty(locationId))
            {
                return;
            }
            foreach (QuestStatusData quest in profile.QuestsData)
            {
                // Only what is still to be done there: not the ones waiting to be handed in.
                if (quest == null || quest.Status != EQuestStatus.Started || !IsSamePlace(quest.Template?.LocationId, locationId))
                {
                    continue;
                }
                _taskCount++;
                string key = quest.Id + " name";
                string name = key.Localized();
                if (!string.IsNullOrEmpty(name) && !name.EndsWith(" name") && name.Length <= 60)
                {
                    Tasks.Add(name.Trim().ToUpperInvariant());
                }
            }
        }

        private static bool IsSamePlace(string a, string b)
        {
            if (string.IsNullOrEmpty(a))
            {
                return false;
            }
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            foreach (string[] ids in SamePlace)
            {
                if (Array.IndexOf(ids, a) >= 0 && Array.IndexOf(ids, b) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The weather was set. The game fills it with made-up weather first and the raid's own
        /// just before it starts, so only what comes in the last steps is passed on.
        /// </summary>
        internal static void NoteWeather(EFT.Weather.IWeatherCurve sky)
        {
            if (!Live || _indoors || sky == null || StartupTracker.Current < (int)StepId.DeployFinal)
            {
                return;
            }
            try
            {
                bool snow = _season == "Winter";
                _weather = sky.Fog >= 0.02f ? "FOG"
                    : sky.Rain >= 0.7f ? (snow ? "HEAVY SNOW" : "HEAVY RAIN")
                    : sky.Rain >= 0.1f ? (snow ? "SNOW" : "RAIN")
                    : sky.Cloudiness >= 0.6f ? "OVERCAST"
                    : sky.Cloudiness < -0.4f ? "CLEAR"
                    : "SCATTERED CLOUD";
            }
            catch (Exception e)
            {
                // Called from the raid's own start: never in its way.
                ClassifiedPlugin.Logger.LogDebug("Raid briefing: no weather: " + e.Message);
            }
        }

        /// <summary>The raid's weather, for the line under the log: once, when it is known.</summary>
        internal static string TakeWeather(bool russian)
        {
            string weather = Live ? _weather : null;
            _weather = null;
            if (weather == null)
            {
                return null;
            }
            string where = Destination;
            return russian
                ? $"ПОГОДА В РАЙОНЕ{(where != null ? " " + where : string.Empty)}: {WeatherRu[weather]}"
                : $"WEATHER OVER {where ?? "THE AREA"}: {weather}";
        }

        private static readonly Dictionary<Light, string[]> English = new Dictionary<Light, string[]>
        {
            {
                Light.Night, new[]
                {
                    "DARK UNTIL MORNING. WHOEVER SWITCHES A LIGHT ON FIRST IS SEEN FIRST.",
                    "NO MOON TO COUNT ON. MOVE SLOWLY, LISTEN OFTEN, SHOOT ONCE.",
                    "NIGHT MOVE. IF YOU HEAR FOOTSTEPS AND THEY ARE NOT YOURS, THEY ARE NOT OURS EITHER."
                }
            },
            {
                Light.Dawn, new[]
                {
                    "FIRST LIGHT. LOW SUN, LONG SHADOWS. KEEP IT BEHIND YOU.",
                    "THE NIGHT SHIFT IS TIRED AND THE DAY SHIFT IS NOT AWAKE. USE IT."
                }
            },
            {
                Light.Day, new[]
                {
                    "FULL DAYLIGHT. YOU CAN SEE EVERYTHING. SO CAN EVERYONE ELSE.",
                    "BROAD DAYLIGHT. CROSS NOTHING YOU CAN GO AROUND.",
                    "GOOD VISIBILITY. WATCH THE WINDOWS, NOT THE DOORS."
                }
            },
            {
                Light.Dusk, new[]
                {
                    "THE LIGHT IS GOING. PLAN THE WAY OUT FOR THE DARK.",
                    "IT WILL BE DARK BEFORE YOU ARE DONE. KNOW YOUR EXTRACT BEFORE THEN."
                }
            },
            { Light.Unknown, new[] { "LEARN THE EXITS BEFORE YOU NEED ONE.", "CLEAR IT ROOM BY ROOM. NOBODY IS COMING IN AFTER YOU." } }
        };

        private static readonly Dictionary<Light, string[]> Russian = new Dictionary<Light, string[]>
        {
            {
                Light.Night, new[]
                {
                    "ДО УТРА ТЕМНО. КТО ПЕРВЫМ ВКЛЮЧИТ СВЕТ, ТОГО ПЕРВЫМ И УВИДЯТ.",
                    "НА ЛУНУ НЕ РАССЧИТЫВАТЬ. ИДТИ МЕДЛЕННО, СЛУШАТЬ ЧАЩЕ, СТРЕЛЯТЬ ОДИН РАЗ.",
                    "НОЧНОЙ ВЫХОД. ЕСЛИ СЛЫШНЫ ШАГИ И ОНИ НЕ ВАШИ, ТО И НЕ НАШИ."
                }
            },
            {
                Light.Dawn, new[]
                {
                    "РАССВЕТ. СОЛНЦЕ НИЗКО, ТЕНИ ДЛИННЫЕ. ДЕРЖАТЬ ЕГО ЗА СПИНОЙ.",
                    "НОЧНАЯ СМЕНА УСТАЛА, ДНЕВНАЯ ЕЩЁ НЕ ПРОСНУЛАСЬ. ПОЛЬЗОВАТЬСЯ."
                }
            },
            {
                Light.Day, new[]
                {
                    "ПОЛНЫЙ ДЕНЬ. ВАМ ВИДНО ВСЁ. ВСЕМ ОСТАЛЬНЫМ ТОЖЕ.",
                    "СВЕТЛО. ЧТО МОЖНО ОБОЙТИ, ТО НЕ ПЕРЕСЕКАТЬ.",
                    "ВИДИМОСТЬ ХОРОШАЯ. СМОТРЕТЬ НА ОКНА, А НЕ НА ДВЕРИ."
                }
            },
            {
                Light.Dusk, new[]
                {
                    "ТЕМНЕЕТ. ПУТЬ ОТХОДА ПЛАНИРОВАТЬ НА НОЧЬ.",
                    "СТЕМНЕЕТ РАНЬШЕ, ЧЕМ ВЫ ЗАКОНЧИТЕ. ВЫХОД ИЗУЧИТЬ ЗАРАНЕЕ."
                }
            },
            { Light.Unknown, new[] { "ВЫХОДЫ ИЗУЧИТЬ ДО ТОГО, КАК ОНИ ПОНАДОБЯТСЯ.", "ЗАЧИЩАТЬ ПО КОМНАТАМ. СЛЕДОМ НИКТО НЕ ПОЙДЁТ." } }
        };

        /// <summary>By the game's season names: English, Russian.</summary>
        private static readonly Dictionary<string, string[]> Seasons = new Dictionary<string, string[]>
        {
            { "Summer", new[] { "THE TREES ARE IN FULL LEAF. GOOD COVER, FOR BOTH SIDES.", "ЛИСТВА ГУСТАЯ. УКРЫТИЕ ХОРОШЕЕ, И ДЛЯ НИХ ТОЖЕ." } },
            { "Autumn", new[] { "THE LEAVES HAVE TURNED. GREEN STANDS OUT.", "ЛИСТВА ПОЖЕЛТЕЛА. ЗЕЛЁНОЕ ЗАМЕТНО." } },
            { "AutumnLate", new[] { "THE TREES ARE BARE. THERE IS LESS COVER THAN YOU REMEMBER.", "ДЕРЕВЬЯ ГОЛЫЕ. УКРЫТИЙ МЕНЬШЕ, ЧЕМ ВЫ ПОМНИТЕ." } },
            { "Winter", new[] { "SNOW ON THE GROUND. DARK CLOTHING SHOWS.", "ЛЕЖИТ СНЕГ. ТЁМНАЯ ФОРМА ЗАМЕТНА." } },
            { "SpringEarly", new[] { "THE SNOW IS GOING. MUD, AND THIN COVER.", "СНЕГ СХОДИТ. ГРЯЗЬ, УКРЫТИЙ МАЛО." } },
            { "Spring", new[] { "NEW GREEN ON THE TREES. THE COVER IS COMING BACK.", "ПОШЛА ЗЕЛЕНЬ. УКРЫТИЙ СТАНОВИТСЯ БОЛЬШЕ." } }
        };

        private static readonly Dictionary<string, string> WeatherRu = new Dictionary<string, string>
        {
            { "FOG", "ТУМАН" }, { "HEAVY SNOW", "СИЛЬНЫЙ СНЕГ" }, { "HEAVY RAIN", "СИЛЬНЫЙ ДОЖДЬ" }, { "SNOW", "СНЕГ" },
            { "RAIN", "ДОЖДЬ" }, { "OVERCAST", "ПАСМУРНО" }, { "CLEAR", "ЯСНО" }, { "SCATTERED CLOUD", "ПЕРЕМЕННАЯ ОБЛАЧНОСТЬ" }
        };

        /// <summary>Puts the raid's own notices in place of two of the run's: where and when, first, and later the tasks to do there.</summary>
        internal static void Apply(Variant variant, System.Random random)
        {
            if (!Live || variant.Notices == null || variant.Notices.Length < 4)
            {
                return;
            }
            bool russian = variant.Faction == Faction.Bear && Overlay.BearRussian;
            string conditions = Conditions(russian, random);
            if (conditions != null)
            {
                variant.Notices[0] = new Notice
                {
                    At = variant.Notices[0].At,
                    Kind = NoticeKind.Memo,
                    From = variant.Faction == Faction.Bear ? (russian ? "ОПЕРАТИВНЫЙ ОТДЕЛ ШТАБА" : "HQ OPERATIONS") : "S3  //  OPERATIONS",
                    Body = conditions
                };
            }
            string tasks = TaskLine(russian, random);
            if (tasks != null)
            {
                variant.Notices[3] = new Notice
                {
                    At = variant.Notices[3].At,
                    Kind = NoticeKind.Intel,
                    From = variant.Faction == Faction.Bear ? (russian ? "РАЗВЕДОТДЕЛ ШТАБА" : "HQ INTELLIGENCE") : "S2  //  TASKING",
                    Body = tasks
                };
            }
        }

        private static string Conditions(bool russian, System.Random random)
        {
            string name = ClassifiedPlugin.ShowMapName.Value ? _name : null;
            if (_light == Light.Unknown && string.IsNullOrEmpty(name))
            {
                return null;
            }
            string head = _clock != null
                ? russian ? $"{(name != null ? name + "," : "ВЫХОД")} ОКОЛО {_clock} ПО МЕСТНОМУ. " : $"{(name != null ? name + "," : "INSERTION")} AROUND {_clock} LOCAL. "
                : name != null ? name + ". " : string.Empty;
            string line = head + Archive.PickLine("brief", (russian ? Russian : English)[_light], random);
            return _season != null && Seasons.TryGetValue(_season, out string[] season) ? line + " " + season[russian ? 1 : 0] : line;
        }

        private static string TaskLine(bool russian, System.Random random)
        {
            if (_taskCount == 0)
            {
                return null;
            }
            string quest = ClassifiedPlugin.ShowMapName.Value && Tasks.Count > 0 ? Tasks[random.Next(Tasks.Count)] : null;
            if (russian)
            {
                return quest == null
                    ? _taskCount == 1 ? "В ЭТОМ РАЙОНЕ ЕСТЬ ОДНА ВАША ЗАДАЧА. БЕЗ РЕЗУЛЬТАТА НЕ ВОЗВРАЩАТЬСЯ."
                        : $"ВАШИХ ЗАДАЧ В ЭТОМ РАЙОНЕ: {_taskCount}. ОДИН ВЫХОД, НЕСКОЛЬКО ДОКЛАДОВ."
                    : _taskCount == 1 ? $"ЗДЕСЬ ВЫПОЛНЯЕТСЯ ЗАДАЧА «{quest}». БЕЗ РЕЗУЛЬТАТА НЕ ВОЗВРАЩАТЬСЯ."
                        : $"ВАШИХ ЗАДАЧ В ЭТОМ РАЙОНЕ: {_taskCount}. СРЕДИ НИХ «{quest}». ОДИН ВЫХОД, НЕСКОЛЬКО ДОКЛАДОВ.";
            }
            return quest == null
                ? _taskCount == 1 ? "ONE OF YOUR OPEN TASKS IS IN THIS AREA. DO NOT COME BACK WITHOUT IT."
                    : $"{_taskCount} OF YOUR OPEN TASKS ARE IN THIS AREA. ONE TRIP, {_taskCount} REPORTS."
                : _taskCount == 1 ? $"\"{quest}\" IS ON THIS GROUND. DO NOT COME BACK WITHOUT IT."
                    : $"{_taskCount} OF YOUR OPEN TASKS ARE ON THIS GROUND, \"{quest}\" AMONG THEM. ONE TRIP, {_taskCount} REPORTS.";
        }
    }
}
