using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    public enum CombatEventType
    {
        // Атаки игрока
        AttackHit,
        AttackMiss,
        AttackCritical,

        // Состояние врагов
        EnemyWounded,
        EnemyNearDeath,
        EnemyDied,
        EnemyRoseAgain,
        EnemySaveSucceeded,
        EnemySaveFailed,
        EnemyBrokeFree,

        // Атаки врагов
        EnemyAttackDeflected,
        ShieldBlock,
        PlayerDamaged,
        PlayerBadlyWounded,
        PlayerDown,
        PlayerSaveSucceeded,

        // Лечение и временные хиты
        PlayerHealed,
        TemporaryHitPointsGained,
        TemporaryHitPointsLost,

        // Заклинания
        SpellCast,
        NoSpellSlot,
        EnemySpellCast,
        SpellCountered,
        CounterspellFailed,
        ConcentrationEnded,
        StatusApplied,
        StatusExpired,

        // Навыки воина
        SkillUsed,
        SkillUnavailable,

        // Ходы
        PlayerTurnStarted,
        EnemyTurnStarted,
        ActionSurgeStarted,

        // Спасброски от смерти
        DeathSaveSuccess,
        DeathSaveFailure,
        PlayerRevived,
        PlayerDied,

        // Прогрессия
        LevelUp,

        Info
    }

    public sealed class CombatEvent
    {
        public CombatEventType Type;
        public Combatant Source;
        public Combatant Target;
        public int Amount;
        public DamageType DamageType;
        public SpellId? Spell;
        public FighterSkill? Skill;
        public StatusKind? Status;
        public bool Critical;
        public string ActionName;
        public string Detail;

        public override string ToString() => Type + ": " + Detail;
    }

    public interface ICombatEventSink
    {
        void Emit(CombatEvent combatEvent);
    }

    public sealed class CombatEventList : ICombatEventSink
    {
        public readonly List<CombatEvent> Events = new List<CombatEvent>();

        public void Emit(CombatEvent combatEvent)
        {
            Events.Add(combatEvent);
        }

        public bool Contains(CombatEventType type)
        {
            foreach (var e in Events)
                if (e.Type == type) return true;
            return false;
        }

        public int Count(CombatEventType type)
        {
            int count = 0;
            foreach (var e in Events)
                if (e.Type == type) count++;
            return count;
        }

        public CombatEvent Last(CombatEventType type)
        {
            for (int i = Events.Count - 1; i >= 0; i--)
                if (Events[i].Type == type) return Events[i];
            return null;
        }
    }
}
