using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        struct Sighting { public Vector3 position; public float seen, recognizedAt; }
        readonly Dictionary<(string observer, string target), Sighting> botSightings =
            new Dictionary<(string, string), Sighting>();
        const int SightingLimit = 20000;
        readonly Queue<(string observer, string target)> sightingOrder = new();

        void ResetBotPerception()
        {
            botSightings.Clear();
            sightingOrder.Clear();
            nextTeamRoles=0;
            teamRoles.Clear();
        }

        void MakeRoomForSighting()
        {
            // Keep recent contacts when an expired one is nearby in the queue.
            // The longest consumer is the flag-thief search, which remembers 30 seconds.
            for (int i = 0; i < 8; i++)
            {
                var oldest = sightingOrder.Dequeue();
                if (Time.time - botSightings[oldest].seen >= 30 || i == 7)
                {
                    botSightings.Remove(oldest);
                    return;
                }
                sightingOrder.Enqueue(oldest);
            }
        }
        bool ObserveOpponent(MatchPlayerFrame observer,MatchPlayerFrame target,out Vector3 position)
            => ObserveOpponent(observer,target,out position,out _);

        bool ObserveOpponent(MatchPlayerFrame observer,MatchPlayerFrame target,out Vector3 position,out bool visible)
        {
            // A new round must not retain information from the previous one.
            var key = (observer.id, target.id);
            visible = VisibleToActor(observer, target);
            bool known=botSightings.TryGetValue(key,out var sighting);
            if(visible)
            {
                if(!known||Time.time-sighting.seen>6)sighting.recognizedAt=Time.time+.18f;
                sighting.position=target.position;sighting.seen=Time.time;
                if (!known)
                {
                    if (sightingOrder.Count == SightingLimit) MakeRoomForSighting();
                    sightingOrder.Enqueue(key);
                }
                botSightings[key]=sighting;
            }
            position=sighting.position;
            return (visible||known&&Time.time-sighting.seen<6)&&Time.time>=sighting.recognizedAt;
        }
    }
}
