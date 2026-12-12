using System;
using System.Collections.Generic;
using UnityEngine;

namespace ORBITAL.UI
{
    [Serializable]
    public struct SubtitleCue
    {
        public float startTime;
        public float endTime;
        public string text;
    }

    [Serializable]
    public struct SubtitleLine
    {
        public float startTime;
        public float endTime;
        public string text;
    }

    /// <summary>
    /// Timed subtitle cue collection synchronized with VR Audio Tour and <see cref="VRAutoSubtitleManager"/>.
    /// Supports both <see cref="SubtitleLine"/> (for ScriptableObject/JSON authoring) and legacy
    /// <see cref="SubtitleCue"/> entries with zero per-frame allocations during playback lookups.
    /// </summary>
    [Serializable]
    public sealed class SubtitleTrackData
    {
        [SerializeField] private SubtitleLine[] lines = Array.Empty<SubtitleLine>();
        [SerializeField] private SubtitleCue[] cues = Array.Empty<SubtitleCue>();
        [SerializeField] private float totalDuration;

        public SubtitleLine[] Lines
        {
            get
            {
                EnsureNormalized();
                return lines;
            }
        }

        public SubtitleCue[] Cues
        {
            get
            {
                EnsureNormalized();
                return cues;
            }
        }

        public int CueCount
        {
            get
            {
                EnsureNormalized();
                return lines != null ? lines.Length : 0;
            }
        }

        public float TotalDuration
        {
            get
            {
                EnsureNormalized();
                return totalDuration;
            }
        }

        public bool HasSubtitles
        {
            get
            {
                EnsureNormalized();
                return lines != null && lines.Length > 0;
            }
        }

        public SubtitleTrackData() { }

        public SubtitleTrackData(SubtitleCue[] cueArray, float duration)
        {
            cues = cueArray ?? Array.Empty<SubtitleCue>();
            lines = new SubtitleLine[cues.Length];
            for (int i = 0; i < cues.Length; i++)
            {
                lines[i] = new SubtitleLine
                {
                    startTime = cues[i].startTime,
                    endTime = cues[i].endTime,
                    text = cues[i].text
                };
            }
            totalDuration = Mathf.Max(0f, duration);
        }

        public SubtitleTrackData(SubtitleLine[] lineArray, float duration = -1f)
        {
            lines = lineArray ?? Array.Empty<SubtitleLine>();
            SyncCuesFromLines(duration);
        }

        public static SubtitleTrackData FromSubtitleLines(SubtitleLine[] entries)
        {
            return new SubtitleTrackData(entries, -1f);
        }

        public static SubtitleTrackData FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new SubtitleTrackData(Array.Empty<SubtitleLine>(), 0f);
            }

            SubtitleTrackData parsed = JsonUtility.FromJson<SubtitleTrackData>(json);
            if (parsed == null)
            {
                return new SubtitleTrackData(Array.Empty<SubtitleLine>(), 0f);
            }

            parsed.EnsureNormalized();
            return parsed;
        }

        public static SubtitleTrackData FromLines(string[] rawLines, float secondsPerLine = 4.5f)
        {
            if (rawLines == null || rawLines.Length == 0)
            {
                return new SubtitleTrackData(Array.Empty<SubtitleLine>(), 0f);
            }

            float segment = Mathf.Max(0.5f, secondsPerLine);
            var valid = new List<SubtitleLine>(rawLines.Length);
            float cursor = 0f;

            for (int i = 0; i < rawLines.Length; i++)
            {
                string line = rawLines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                float end = cursor + segment;
                valid.Add(new SubtitleLine
                {
                    startTime = cursor,
                    endTime = end,
                    text = line.Trim()
                });
                cursor = end;
            }

            return new SubtitleTrackData(valid.ToArray(), cursor);
        }

        public bool TryGetLineAtTime(
            float timeSeconds,
            out SubtitleLine activeLine,
            out float normalizedLineProgress,
            out float silenceGapDuration)
        {
            EnsureNormalized();
            activeLine = default;
            normalizedLineProgress = 0f;

            if (lines == null || lines.Length == 0)
            {
                silenceGapDuration = float.PositiveInfinity;
                return false;
            }

            float t = Mathf.Max(0f, timeSeconds);
            for (int i = 0; i < lines.Length; i++)
            {
                SubtitleLine entry = lines[i];
                if (t >= entry.startTime && t <= entry.endTime)
                {
                    activeLine = entry;
                    float span = entry.endTime - entry.startTime;
                    normalizedLineProgress = span > 0.001f
                        ? Mathf.Clamp01((t - entry.startTime) / span)
                        : 1f;
                    silenceGapDuration = 0f;
                    return true;
                }
            }

            if (t < lines[0].startTime)
            {
                silenceGapDuration = Mathf.Max(0f, lines[0].startTime);
                return false;
            }

            for (int i = 0; i < lines.Length - 1; i++)
            {
                if (t > lines[i].endTime && t < lines[i + 1].startTime)
                {
                    silenceGapDuration = Mathf.Max(0f, lines[i + 1].startTime - lines[i].endTime);
                    return false;
                }
            }

            silenceGapDuration = float.PositiveInfinity;
            return false;
        }

        public string GetTextAtTime(float timeSeconds)
        {
            EnsureNormalized();
            if (lines == null || lines.Length == 0)
            {
                return string.Empty;
            }

            if (TryGetLineAtTime(timeSeconds, out SubtitleLine active, out _, out _))
            {
                return active.text ?? string.Empty;
            }

            if (timeSeconds < lines[0].startTime)
            {
                return lines[0].text ?? string.Empty;
            }

            return lines[lines.Length - 1].text ?? string.Empty;
        }

        private void EnsureNormalized()
        {
            if ((lines == null || lines.Length == 0) && cues != null && cues.Length > 0)
            {
                lines = new SubtitleLine[cues.Length];
                for (int i = 0; i < cues.Length; i++)
                {
                    lines[i] = new SubtitleLine
                    {
                        startTime = cues[i].startTime,
                        endTime = cues[i].endTime,
                        text = cues[i].text
                    };
                }
            }
            else if ((cues == null || cues.Length != (lines != null ? lines.Length : 0)) && lines != null)
            {
                SyncCuesFromLines(totalDuration > 0f ? totalDuration : -1f);
            }

            if (totalDuration <= 0f && lines != null && lines.Length > 0)
            {
                float maxEnd = 0f;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].endTime > maxEnd)
                    {
                        maxEnd = lines[i].endTime;
                    }
                }
                totalDuration = maxEnd;
            }
        }

        private void SyncCuesFromLines(float durationOverride)
        {
            if (lines == null)
            {
                lines = Array.Empty<SubtitleLine>();
            }

            cues = new SubtitleCue[lines.Length];
            float maxEnd = 0f;
            for (int i = 0; i < lines.Length; i++)
            {
                cues[i] = new SubtitleCue
                {
                    startTime = lines[i].startTime,
                    endTime = lines[i].endTime,
                    text = lines[i].text
                };
                if (lines[i].endTime > maxEnd)
                {
                    maxEnd = lines[i].endTime;
                }
            }

            totalDuration = durationOverride >= 0f ? durationOverride : maxEnd;
        }
    }
}
