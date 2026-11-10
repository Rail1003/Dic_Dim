namespace DiceAndDimensions.Rules
{
    public enum TurnPhase
    {
        /// <summary>Боя нет.</summary>
        None,
        /// <summary>Время действия игрока — 6 секунд.</summary>
        PlayerAction,
        /// <summary>Ход противников.</summary>
        EnemyTurn,
        /// <summary>Игрок без сознания: идут спасброски от смерти.</summary>
        DeathSaves
    }

    public enum TurnTick
    {
        Nothing,
        /// <summary>Таймер истёк, но сработал «Всплеск действий»: время действия началось заново.</summary>
        ActionSurgeStarted,
        /// <summary>Время действия закончилось — наступает ход противников.</summary>
        PlayerActionEnded
    }

    /// <summary>
    /// Менеджер ходов (GDD, разделы 3 и 10): таймер времени действия на 6 секунд,
    /// смена хода игрока и хода противников, «Всплеск действий».
    /// Раунд = время действия игрока + ход противников.
    /// </summary>
    public sealed class TurnManager
    {
        public const float ActionWindowSeconds = 6f;

        public TurnPhase Phase { get; private set; } = TurnPhase.None;
        public float TimeLeft { get; private set; }
        /// <summary>Номер текущего раунда, начиная с 1.</summary>
        public int Round { get; private set; }
        public bool ActionSurgeQueued { get; private set; }
        /// <summary>Сейчас идёт второе время действия подряд от «Всплеска действий».</summary>
        public bool InSurgeWindow { get; private set; }

        /// <summary>Доля оставшегося времени действия, 0…1.</summary>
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

        /// <summary>Поставить «Всплеск действий» в очередь: он сработает, когда таймер истечёт.</summary>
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

        /// <summary>Досрочно завершить время действия (например, все враги повержены).</summary>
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
