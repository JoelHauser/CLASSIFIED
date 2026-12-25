using System;
using System.Collections.Generic;
using System.Globalization;

namespace CLASSIFIED
{
    /// <summary>
    /// How long each step took in the last few loads, kept apart by what was loading: a launch, a
    /// later sign-in, the way back from a raid, and every map's raid load on its own. A step's
    /// usual time is the middle one of those, so one odd load (a cold disk, an alt-tab) does not
    /// throw the next one's bar off.
    /// </summary>
    internal static class LoadHistory
    {
        private const int Keep = 5;

        /// <summary>Recorded for a step the load passed over.</summary>
        internal const float NotRun = -1f;

        /// <summary>Starts a line of history in the timings file: H.context.step=seconds;seconds;...</summary>
        private const string LinePrefix = "H.";

        private static readonly Dictionary<string, List<float>[]> Contexts = new Dictionary<string, List<float>[]>(StringComparer.Ordinal);

        internal static void Clear() => Contexts.Clear();

        /// <summary>Whether anything at all is known about this kind of load.</summary>
        internal static bool Has(string context) => context != null && Contexts.ContainsKey(context);

        /// <summary>Whether this step was part of a recorded load, run or passed over.</summary>
        internal static bool Has(string context, int step) => Samples(context, step) != null;

        /// <summary>Whether this step ran in at least one of the recorded loads.</summary>
        internal static bool Ran(string context, int step)
        {
            List<float> samples = Samples(context, step);
            return samples != null && samples.Exists(s => s >= 0f);
        }

        internal static void Add(string context, int step, float seconds)
        {
            if (!Contexts.TryGetValue(context, out List<float>[] steps))
            {
                Contexts[context] = steps = new List<float>[StartupTracker.StepCount];
            }
            List<float> samples = steps[step] ?? (steps[step] = new List<float>(Keep + 1));
            samples.Add(seconds < 0f ? NotRun : seconds);
            if (samples.Count > Keep)
            {
                samples.RemoveAt(0);
            }
        }

        /// <summary>What the step adds to a typical load: the loads that passed over it count as nothing.</summary>
        internal static float Share(string context, int step)
        {
            var values = new List<float>();
            foreach (float s in Samples(context, step))
            {
                values.Add(Math.Max(0f, s));
            }
            return Median(values);
        }

        /// <summary>How long the step takes when it does run, or <paramref name="guess"/> if it never has.</summary>
        internal static float Typical(string context, int step, float guess)
        {
            List<float> values = Samples(context, step).FindAll(s => s >= 0f);
            return values.Count > 0 ? Median(values) : guess;
        }

        /// <summary>The history's key for a map: its day and night, or low and high level, versions load alike.</summary>
        internal static string MapKey(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }
            id = id.ToLowerInvariant();
            if (id.StartsWith("factory4_", StringComparison.Ordinal))
            {
                return "factory4";
            }
            if (id == "sandbox_high" || id == "sandbox_start")
            {
                return "sandbox";
            }
            char[] key = id.ToCharArray();
            for (int i = 0; i < key.Length; i++)
            {
                if (!char.IsLetterOrDigit(key[i]))
                {
                    key[i] = '_';
                }
            }
            return new string(key);
        }

        /// <summary>Reads one line of the timings file. False if it is not a line of history.</summary>
        internal static bool Read(string name, string value)
        {
            if (!name.StartsWith(LinePrefix, StringComparison.Ordinal))
            {
                return false;
            }
            int dot = name.LastIndexOf('.');
            if (dot > LinePrefix.Length && Enum.TryParse(name.Substring(dot + 1), out StepId id) && Enum.IsDefined(typeof(StepId), id))
            {
                string context = name.Substring(LinePrefix.Length, dot - LinePrefix.Length);
                foreach (string part in value.Split(';'))
                {
                    if (float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds)
                        && !float.IsNaN(seconds) && !float.IsInfinity(seconds))
                    {
                        Add(context, (int)id, seconds);
                    }
                }
            }
            return true;
        }

        internal static void Write(List<string> lines)
        {
            foreach (KeyValuePair<string, List<float>[]> context in Contexts)
            {
                for (int i = 0; i < context.Value.Length; i++)
                {
                    if (context.Value[i] != null)
                    {
                        lines.Add(LinePrefix + context.Key + "." + (StepId)i + "="
                            + string.Join(";", context.Value[i].ConvertAll(s => s.ToString("0.###", CultureInfo.InvariantCulture)).ToArray()));
                    }
                }
            }
        }

        private static List<float> Samples(string context, int step) =>
            context != null && Contexts.TryGetValue(context, out List<float>[] steps) ? steps[step] : null;

        private static float Median(List<float> values)
        {
            values.Sort();
            int middle = values.Count / 2;
            return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2f;
        }
    }
}
