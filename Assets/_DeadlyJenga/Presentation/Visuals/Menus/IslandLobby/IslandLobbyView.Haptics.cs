using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandLobbyView
    {
        object hoveredChoice;

        // Light controller tick when the aim moves onto a new terminal button.
        void HoverTick(object choice)
        {
            if (ReferenceEquals(choice, hoveredChoice)) return;
            hoveredChoice = choice;
            if (choice != null && NetworkActors.Alive(Player) && Player.IsVR)
                DeadlyJenga.CandyAudio.CandyFeedback.MenuHover();
        }
    }
}
