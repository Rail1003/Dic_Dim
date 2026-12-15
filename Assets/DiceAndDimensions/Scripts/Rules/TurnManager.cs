namespace DiceAndDimensions.Rules
{
    public enum TurnPhase
    {
        None,
        PlayerAction,
        EnemyTurn,
        DeathSaves
    }

    public enum TurnTick
    {
        Nothing,
        ActionSurgeStarted,
        PlayerActionEnded
    }

    public sealed class TurnManager
    {
        public const float ActionWindowSeconds = 6f;

        public TurnPhase Phase { get; private set; } = TurnPhase.None;
        public float TimeLeft { get; private set; }
        public int Round { get; private set; }
        public bool ActionSurgeQueued { get; private set; }
        public bool InSurgeWindow { get; private set; }

        public float TimeFraction => Phase == TurnPhase.PlayerAction ? TimeLeft / ActionWindowSeconds : 0f;

        public void Reset()
        {
            Phase = TurnPhase.None;
            TimeLeft = 0f;
            Round = 0;
            ActionSurgeQueued = false;
            InSurgeWindow = false;
        }

        public void StartPlayerAction()
        {
            Round++;
            Phase = TurnPhase.PlayerAction;
            TimeLeft = ActionWindowSeconds;
            ActionSurgeQueued = false;
            InSurgeWindow = false;
        }

        public bool QueueActionSurge()
        {
            if (Phase != TurnPhase.PlayerAction || ActionSurgeQueued || InSurgeWindow) return false;
            ActionSurgeQueued = true;
            return true;
        }

        public TurnTick Tick(float deltaSeconds)
        {
            if (Phase != TurnPhase.PlayerAction) return TurnTick.Nothing;

            TimeLeft -= deltaSeconds;
            if (TimeLeft > 0f) return TurnTick.Nothing;

            if (ActionSurgeQueued)
            {
                ActionSurgeQueued = false;
                InSurgeWindow = true;
                TimeLeft = ActionWindowSeconds;
                return TurnTick.ActionSurgeStarted;
            }

            EndPlayerAction();
            return TurnTick.PlayerActionEnded;
        }

        public void EndPlayerAction()
        {
            if (Phase != TurnPhase.PlayerAction) return;
            TimeLeft = 0f;
            ActionSurgeQueued = false;
            InSurgeWindow = false;
            Phase = TurnPhase.EnemyTurn;
        }

        public void EnterDeathSaves()
        {
            Phase = TurnPhase.DeathSaves;
            TimeLeft = 0f;
            ActionSurgeQueued = false;
            InSurgeWindow = false;
        }

        public void Stop()
        {
            Phase = TurnPhase.None;
            TimeLeft = 0f;
            ActionSurgeQueued = false;
            InSurgeWindow = false;
        }
    }
}
