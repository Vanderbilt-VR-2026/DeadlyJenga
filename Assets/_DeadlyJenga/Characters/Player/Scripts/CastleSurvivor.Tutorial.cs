using System;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleSurvivor : ITutorialTraversal
    {
        sealed class TraversalLesson : IDisposable
        {
            public CastleSurvivor owner;
            public bool vault, climb;
            public void Dispose()
            {
                if (owner && owner.lesson == this) owner.lesson = null;
                owner = null;
            }
        }

        TraversalLesson lesson;
        bool InLesson => lesson != null && Services.Session is ILobbyControls && Services.Session.Player == this;
        bool LessonVault => !InLesson || lesson.vault;
        bool LessonClimb => !InLesson || lesson.climb;
        public IDisposable LimitTraversal(bool vault, bool climb)
        {
            lesson?.Dispose();
            if (!climb && Climbing) ResetClimb(false);
            if (!vault && Vaulting) { Vaulting=false; vaultSurface=null; vaultTime=0; }
            lesson = new TraversalLesson { owner = this, vault = vault, climb = climb };
            return lesson;
        }
    }
}
