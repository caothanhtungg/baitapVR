using UnityEngine;

namespace ORBITAL.UI
{
    /// <summary>
    /// Reusable ScriptableObject asset holding timed <see cref="SubtitleTrackData"/> entries
    /// (<see cref="SubtitleLine"/> list) for Inspector/artist authoring.
    /// </summary>
    [CreateAssetMenu(fileName = "SubtitleTrack", menuName = "ORBITAL/Audio/Subtitle Track Data")]
    public sealed class SubtitleTrackAsset : ScriptableObject
    {
        [SerializeField] private SubtitleTrackData track = new SubtitleTrackData();

        public SubtitleTrackData Track => track;

        public void SetTrack(SubtitleTrackData trackData)
        {
            track = trackData ?? new SubtitleTrackData();
        }
    }
}
