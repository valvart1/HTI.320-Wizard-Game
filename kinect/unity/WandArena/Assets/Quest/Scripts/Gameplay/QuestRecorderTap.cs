using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Passes what the AudioListener hears (the final mix) to QuestRecorder for audio.wav. QuestRecorder adds it to
    /// the listener's GameObject at run time, only while -quest-record records; the sound itself is not changed.
    /// </summary>
    public class QuestRecorderTap : MonoBehaviour
    {
        // On the audio thread. On the listener's GameObject this is called with the whole mix.
        private void OnAudioFilterRead(float[] data, int channels)
        {
            QuestRecorder.Hear(data, channels);
        }
    }
}
