using System;
using System.Collections.Generic;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    // Passes the Play menu (Q102) on to the room, which owns its rules.
    public sealed partial class CastlePlaySession : IPlayMenuControls
    {
        RoomGameExperience PlayMenu=>RoomGameExperience.Ensure(IslandRoomConnection.Instance);
        public bool PlayMenuActive=>PlayMenu?.PlayMenuActive??false;
        public bool CanChoosePlay=>PlayMenu?.CanChoosePlay??false;
        public IReadOnlyList<LobbyOption> PlayPvpModes=>PlayMenu?.PlayPvpModes??Array.Empty<LobbyOption>();
        public string PlaySurvivalMode=>PlayMenu?.PlaySurvivalMode??"survival";
        public IReadOnlyList<LobbyOption> PlayMaps(string modeId)=>PlayMenu?.PlayMaps(modeId)??Array.Empty<LobbyOption>();
        public void StartAutoPlay(PlayScope scope)=>PlayMenu?.StartAutoPlay(scope);
        public void StartPlay(string modeId,string mapId)=>PlayMenu?.StartPlay(modeId,mapId);
        public PlayScope AutoPlayScope=>PlayMenu?.AutoPlayScope??PlayScope.None;
        public bool PlayStarting=>PlayMenu?.PlayStarting??false;
        public string PlayNextTitle=>PlayMenu?.PlayNextTitle??"";
        public float PlayCountdown=>PlayMenu?.PlayCountdown??0;
        public bool CanStopPlay=>PlayMenu?.CanStopPlay??false;
        public void StopPlay()=>PlayMenu?.StopPlay();
    }
}
