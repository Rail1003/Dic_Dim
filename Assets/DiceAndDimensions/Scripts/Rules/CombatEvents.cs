using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    /// <summary>
    /// Именованные события боя (GDD, раздел 10, «Генератор событий»). Слой обратной связи
    /// переводит их в анимации, звук и вибрацию; числа из <see cref="CombatEvent.Detail"/>
    /// видны только в дебаг-оверлее.
    /// </summary>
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
        /// <summary>«Стойкость нежити»: зомби должен был пасть, но поднялся.</summary>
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

        /// <summary>Только текст для дебаг-оверлея.</summary>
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
        /// <summary>Атака была критической (для событий об уроне).</summary>
        public bool Critical;
        /// <summary>Название атаки или заклинания противника.</summary>
        public string ActionName;
        /// <summary>Полная расшифровка с цифрами — только для дебаг-оверлея.</summary>
        public string Detail;

        public override string ToString() => Type + ": " + Detail;
    }

    public interface ICombatEventSink
    {
        void Emit(CombatEvent combatEvent);
    }

    /// <summary>Простой приёмник, который складывает события в список (для тестов и отложенного показа).</summary>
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
