namespace NOReplay
{
    /// <summary>
    /// A thrown part is removed from the replay clock, including when the
    /// shooter ghost has already been switched off.
    /// </summary>
    public static class DebrisLife
    {
        public static bool Expired(bool playing, float now, float born, float life)
        {
            return Expired(playing, now, born, life, born);
        }

        /// <summary>
        /// <paramref name="restAt"/> is the replay time the piece meets the ground.
        /// Negative means it is still in the air, so the life has not started.
        /// Seeking back before <paramref name="born"/> still removes it.
        /// </summary>
        public static bool Expired(bool playing, float now, float born, float life, float restAt)
        {
            if (!playing) return true;
            if (now + 0.02f < born) return true;
            if (restAt < 0f) return false;
            return life > 0f && now > restAt + life;
        }
    }
}
