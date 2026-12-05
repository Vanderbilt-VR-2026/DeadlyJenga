using System.Collections.Generic;

namespace DeadlyJenga.Core
{
    // Which games an Auto Play cycle draws from.
    public enum PlayScope { None, Everything, Pvp, Survival }

    // The Play lobby's menu (reached from the opening menu's PLAY MODE): one big AUTO PLAY,
    // CUSTOM PLAY (PvP modes and their maps, Disaster Survival maps) and STOP AUTO PLAY.
    // GameSession owns the rules and the repeating cycle; Presentation draws the buttons and calls these.
    public interface IPlayMenuControls
    {
        bool PlayMenuActive { get; }                       // this room is the Play lobby
        bool CanChoosePlay { get; }                        // the local player may start a game now
        IReadOnlyList<LobbyOption> PlayPvpModes { get; }   // PvP modes Play offers (approved maps only)
        string PlaySurvivalMode { get; }                   // the Disaster Survival mode id
        IReadOnlyList<LobbyOption> PlayMaps(string modeId); // approved maps that support the mode
        void StartAutoPlay(PlayScope scope);               // starts a repeating cycle within the scope
        void StartPlay(string modeId, string mapId);       // one game on this map + mode
        PlayScope AutoPlayScope { get; }                   // the running cycle, None when there is none
        bool PlayStarting { get; }                         // a game is queued, counting down or loading
        string PlayNextTitle { get; }                      // "VIP · Castle" once a game is drawn, else ""
        float PlayCountdown { get; }                       // seconds until the queued game starts
        bool CanStopPlay { get; }
        void StopPlay();                                   // ends the cycle; in a match also returns to the lobby
    }
}
