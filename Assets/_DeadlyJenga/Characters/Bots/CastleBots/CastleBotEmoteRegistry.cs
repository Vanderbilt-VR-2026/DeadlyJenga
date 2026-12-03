using UnityEngine;

namespace DeadlyJenga.CastleBots
{
    public sealed class CastleBotEmoteRegistry : MonoBehaviour
    {
        internal static CastleBotEmotes GetOrAttach(GameObject bot)
        {
            return bot.TryGetComponent<CastleBotEmotes>(out var emotes)
                ? emotes
                : bot.AddComponent<CastleBotEmotes>();
        }
    }
}
