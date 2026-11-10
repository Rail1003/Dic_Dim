using System;
using System.Collections.Generic;

namespace DiceAndDimensions.Rules
{
    /// <summary>Что произошло с хитами при получении урона.</summary>
    public readonly struct DamageApplication
    {
        /// <summary>Сколько урона поглотили временные хиты.</summary>
        public readonly int Absorbed;
        /// <summary>Сколько обычных хитов потеряно.</summary>
        public readonly int Lost;
        /// <summary>Временные хиты были и закончились именно от этого урона.</summary>
        public readonly bool TemporaryDepleted;

        public DamageApplication(int absorbed, int lost, bool temporaryDepleted)
        {
            Absorbed = absorbed;
            Lost = lost;
            TemporaryDepleted = temporaryDepleted;
        }
    }

    /// <summary>
    /// Хиты и временные хиты. Временные хиты расходуются первыми и не складываются:
    /// при новом источнике остаётся большее значение (GDD, раздел 3).
    /// </summary>
    public sealed class HitPoints
    {
        public int Max { get; private set; }
        public int Current { get; private set; }
        public int Temporary { get; private set; }

        public HitPoints(int max)
        {
            Max = Math.Max(1, max);
            Current = Max;
        }

        public float Fraction => Max <= 0 ? 0f : (float)Current / Max;
        public bool IsZero => Current <= 0;

        public void IncreaseMax(int amount)
        {
            Max += Math.Max(0, amount);
        }

        public void RestoreFull()
        {
            Current = Max;
        }

        public void SetCurrent(int value)
        {
            Current = Math.Max(0, Math.Min(Max, value));
        }

        /// <summary>Возвращает, сколько хитов реально восстановлено.</summary>
        public int Heal(int amount)
        {
            if (amount <= 0) return 0;
            int before = Current;
            Current = Math.Min(Max, Current + amount);
            return Current - before;
        }

        /// <summary>Временные хиты не складываются — остаётся большее значение. Возвращает true, если значение выросло.</summary>
        public bool GrantTemporary(int amount)
        {
            if (amount <= Temporary) return false;
            Temporary = amount;
            return true;
        }

        public void ClearTemporary()
        {
            Temporary = 0;
        }

        public DamageApplication Apply(int damage)
        {
            if (damage <= 0) return new DamageApplication(0, 0, false);
            int absorbed = Math.Min(Temporary, damage);
            bool hadTemporary = Temporary > 0;
            Temporary -= absorbed;
            int rest = damage - absorbed;
            int lost = Math.Min(Current, rest);
            Current -= lost;
            return new DamageApplication(absorbed, lost, hadTemporary && Temporary == 0);
        }
    }

    public enum StatusKind
    {
        /// <summary>Скорость снижена («Луч холода», лёд от «Града»).</summary>
        Slowed,
        /// <summary>«Защита от оружия»: сопротивление дробящему, колющему и рубящему урону.</summary>
        BladeWard,
        /// <summary>Заклинание «Щит»: +5 к КД до начала следующего хода.</summary>
        ShieldSpell,
        /// <summary>«Меткий удар»: преимущество на первую атаку по цели в следующем раунде.</summary>
        TrueStrikeMark,
        /// <summary>Опутан «Каменной дланью».</summary>
        Restrained,
        /// <summary>«Удар по разуму»: цель вычитает 1к6 из атак и проверок.</summary>
        MindStrike,
        /// <summary>«Кислотная бомба»: ещё 5к4 урона в конце следующего хода цели.</summary>
        AcidBurn
    }

    public sealed class StatusEffect
    {
        public StatusKind Kind;
        /// <summary>Сколько раундов осталось; меньше нуля — пока не снимут явно.</summary>
        public int RoundsLeft;
        public int Value;
    }

    /// <summary>Общая основа персонажа игрока и противника.</summary>
    public abstract class Combatant
    {
        readonly List<StatusEffect> _effects = new List<StatusEffect>();

        public string Name { get; protected set; }
        public AbilityScores Abilities { get; protected set; }
        public HitPoints Hp { get; protected set; }

        public abstract int ArmorClass { get; }
        public abstract int ProficiencyBonus { get; }

        public bool IsAlive => Hp != null && Hp.Current > 0;
        public IReadOnlyList<StatusEffect> Effects => _effects;

        /// <summary>Модификатор спасброска: модификатор характеристики и, если есть владение, бонус мастерства.</summary>
        public virtual int SaveModifier(Ability ability) => Abilities.Modifier(ability);

        public bool Has(StatusKind kind) => Get(kind) != null;

        public StatusEffect Get(StatusKind kind)
        {
            for (int i = 0; i < _effects.Count; i++)
                if (_effects[i].Kind == kind) return _effects[i];
            return null;
        }

        /// <summary>Накладывает эффект; повторное наложение обновляет длительность.</summary>
        public StatusEffect AddEffect(StatusKind kind, int rounds, int value = 0)
        {
            var effect = Get(kind);
            if (effect == null)
            {
                effect = new StatusEffect { Kind = kind };
                _effects.Add(effect);
            }
            effect.RoundsLeft = rounds;
            effect.Value = value;
            return effect;
        }

        public bool RemoveEffect(StatusKind kind)
        {
            for (int i = 0; i < _effects.Count; i++)
            {
                if (_effects[i].Kind != kind) continue;
                _effects.RemoveAt(i);
                return true;
            }
            return false;
        }

        public void ClearEffects()
        {
            _effects.Clear();
        }

        /// <summary>Уменьшает длительность эффектов на один раунд и возвращает те, что закончились.</summary>
        public List<StatusEffect> TickEffects()
        {
            List<StatusEffect> expired = null;
            for (int i = _effects.Count - 1; i >= 0; i--)
            {
                var effect = _effects[i];
                if (effect.RoundsLeft < 0) continue;
                effect.RoundsLeft--;
                if (effect.RoundsLeft > 0) continue;
                _effects.RemoveAt(i);
                if (expired == null) expired = new List<StatusEffect>();
                expired.Add(effect);
            }
            return expired;
        }
    }
}
