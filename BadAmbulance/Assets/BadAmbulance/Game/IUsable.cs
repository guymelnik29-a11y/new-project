namespace BadAmbulance
{
    /// <summary>Something a player can aim at and press E on.</summary>
    public interface IUsable
    {
        /// <summary>What E would do now, for the bar at the bottom of the screen. Null when it can do nothing.</summary>
        string ActionFor(Player player);

        /// <summary>Called on the computer of the player who pressed E. Must ask the host for anything that others see.</summary>
        void Act(Player player);
    }
}
