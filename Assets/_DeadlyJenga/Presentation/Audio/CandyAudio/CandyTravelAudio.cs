using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed class CandyTravelAudio : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()
        {
            GameEvents.DepartureStarted+=Begin;
            GameEvents.Emoted+=Arrival;
            GameEvents.HomeStarted+=Prewarm;
            GameEvents.LobbyStarted+=Prewarm;
        }

        // Load the travel clips while a menu is idle, so the click that starts the flyout does not wait on disk.
        static void Prewarm(GameObject _)
        {
            var engine=CandyAudioEngine.Instance;
            if(!engine)return;
            foreach(var sound in new[]{CandySound.BeamFlyout,CandySound.BeamArrival})
                if(engine.TryGetCue(sound,out var cue)&&cue!=null&&cue.variants!=null)
                    foreach(var clip in cue.variants)
                        if(clip&&clip.loadState==AudioDataLoadState.Unloaded)clip.LoadAudioData();
        }

        static void Begin(float seconds) => CandySoundSuite.Local(CandySound.BeamFlyout);

        static void Arrival(GameObject who,string cue)
        {
            if(!who||(cue!="SpawnArrival"&&cue!="PlayerArrival"))return;
            bool local=who==Services.Session?.Player?.gameObject;
            CandyAudioEngine.Instance?.Play(CandySound.BeamArrival,who.transform.position,local?1:.5f,local:local);
        }
    }
}
