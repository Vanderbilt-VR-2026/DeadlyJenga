namespace DeadlyJenga.CandyPlayers
{
    // Decides when the Auto play position moves between controller play and bare-hand play.
    // Plain logic with no device reads, so an editor check can feed it made-up frames.
    // - Manual (auto off): never switches.
    // - To hands: a bare hand is tracked on a side whose controller is put down (not tracked),
    //   and that lasts HandsDelay seconds. Short tracking blips reset the timer.
    // - Back to controllers: a put-down controller is tracked again AND has real input (button,
    //   trigger, grip or stick), and stays tracked for ControllersDelay seconds.
    //   The controller still held in the other hand never switches back by itself.
    // - Handedness is not an input here: auto never changes the dominant hand.
    public sealed class InputModeSwitch
    {
        public const float HandsDelay = .6f, ControllersDelay = .25f;

        public struct Side
        {
            public bool handTracked;        // bare-hand skeleton is tracked on this side
            public bool controllerTracked;  // this side's controller is tracked (held)
            public bool controllerInput;    // this side's controller has input this frame
        }

        public bool HandsActive { get; private set; }
        bool putDownLeft, putDownRight;
        bool returnLeft;
        float handsSince = -1, controllersSince = -1;

        public void Reset()
        {
            HandsActive = false;
            putDownLeft = putDownRight = false;
            handsSince = controllersSince = -1;
        }

        // Returns true only on the frame the mode changes.
        public bool Step(bool auto, Side left, Side right, float now)
        {
            if (!auto) { Reset(); return false; }
            bool bareLeft = left.handTracked && !left.controllerTracked;
            bool bareRight = right.handTracked && !right.controllerTracked;

            if (!HandsActive)
            {
                if (!bareLeft && !bareRight) { handsSince = -1; return false; }
                if (handsSince < 0) handsSince = now;
                if (now - handsSince < HandsDelay) return false;
                HandsActive = true;
                putDownLeft = bareLeft; putDownRight = bareRight;
                handsSince = controllersSince = -1;
                return true;
            }

            putDownLeft |= bareLeft; putDownRight |= bareRight;
            bool leftBack = putDownLeft && left.controllerTracked;
            bool rightBack = putDownRight && right.controllerTracked;
            if (controllersSince < 0)
            {
                if (leftBack && left.controllerInput) returnLeft = true;
                else if (rightBack && right.controllerInput) returnLeft = false;
                else return false;
                controllersSince = now;
            }
            if (!(returnLeft ? leftBack : rightBack)) { controllersSince = -1; return false; }
            if (now - controllersSince < ControllersDelay) return false;
            Reset();
            return true;
        }

        // The weapon / dominant hand is the player's setting only. Holding a single controller
        // in the other hand never moves it.
        public static bool WeaponHandLeft(bool preferredLeft, bool singleController, bool singleControllerLeft) => preferredLeft;
    }
}
