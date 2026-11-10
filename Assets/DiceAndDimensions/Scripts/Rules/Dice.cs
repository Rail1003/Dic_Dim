using System;
using System.Collections.Generic;
using System.Text;

namespace DiceAndDimensions.Rules
{
    /// <summary>
    /// Источник случайности. Движок правил получает его извне, чтобы тесты могли задать seed
    /// (GDD, раздел 10: «генератор случайных чисел с заданным seed для тестов»).
    /// </summary>
    public interface IRandomSource
    {
        /// <summary>Целое число в диапазоне [minInclusive; maxInclusive].</summary>
        int Range(int minInclusive, int maxInclusive);
    }

    public sealed class SeededRandom : IRandomSource
    {
        readonly Random _random;

        public SeededRandom() { _random = new Random(); }
        public SeededRandom(int seed) { _random = new Random(seed); }

        public int Range(int minInclusive, int maxInclusive) => _random.Next(minInclusive, maxInclusive + 1);
    }

    /// <summary>
    /// Заранее заданная последовательность бросков — для тестов. Когда очередь заканчивается,
    /// значения берутся из запасного генератора.
    /// </summary>
    public sealed class ScriptedRandom : IRandomSource
    {
        readonly Queue<int> _values = new Queue<int>();
        readonly IRandomSource _fallback;

        public ScriptedRandom(params int[] values) : this(new SeededRandom(1), values) { }

        public ScriptedRandom(IRandomSource fallback, params int[] values)
        {
            _fallback = fallback;
            Enqueue(values);
        }

        public void Enqueue(params int[] values)
        {
            foreach (var value in values) _values.Enqueue(value);
        }

        public int Range(int minInclusive, int maxInclusive)
        {
            if (_values.Count == 0) return _fallback.Range(minInclusive, maxInclusive);
            var value = _values.Dequeue();
            if (value < minInclusive) value = minInclusive;
            if (value > maxInclusive) value = maxInclusive;
            return value;
        }
    }

    public enum RollMode { Normal, Advantage, Disadvantage }

    /// <summary>Результат броска к20 (с преимуществом или помехой — два броска).</summary>
    public readonly struct D20Roll
    {
        public readonly int Natural;
        public readonly int First;
        public readonly int Second;
        public readonly RollMode Mode;

        public D20Roll(int first, int second, RollMode mode)
        {
            First = first;
            Second = second;
            Mode = mode;
            switch (mode)
            {
                case RollMode.Advantage: Natural = Math.Max(first, second); break;
                case RollMode.Disadvantage: Natural = Math.Min(first, second); break;
                default: Natural = first; break;
            }
        }

        public string Describe()
        {
            switch (Mode)
            {
                case RollMode.Advantage: return "к20=" + Natural + " (преимущество: " + First + "/" + Second + ")";
                case RollMode.Disadvantage: return "к20=" + Natural + " (помеха: " + First + "/" + Second + ")";
                default: return "к20=" + Natural;
            }
        }
    }

    /// <summary>Результат броска костей: сумма и расшифровка для дебаг-оверлея.</summary>
    public readonly struct DiceResult
    {
        public readonly int Total;
        public readonly string Text;

        public DiceResult(int total, string text)
        {
            Total = total;
            Text = text;
        }
    }

    /// <summary>Выражение вида «2к6+3».</summary>
    public readonly struct DiceExpression
    {
        public readonly int Count;
        public readonly int Sides;
        public readonly int Bonus;

        public DiceExpression(int count, int sides, int bonus = 0)
        {
            Count = count;
            Sides = sides;
            Bonus = bonus;
        }

        public static DiceExpression D(int count, int sides, int bonus = 0) => new DiceExpression(count, sides, bonus);

        public DiceExpression WithBonus(int bonus) => new DiceExpression(Count, Sides, bonus);
        public DiceExpression WithCount(int count) => new DiceExpression(count, Sides, Bonus);

        public double Average => Count * (Sides + 1) / 2.0 + Bonus;
        public int Minimum => Count + Bonus;
        public int Maximum => Count * Sides + Bonus;

        /// <summary>Бросок. При критическом попадании кости (не бонус) бросаются дважды.</summary>
        public DiceResult Roll(IRandomSource rng, bool doubleDice = false)
        {
            int count = doubleDice ? Count * 2 : Count;
            int total = Bonus;
            var text = new StringBuilder();
            text.Append(count).Append('к').Append(Sides).Append('[');
            for (int i = 0; i < count; i++)
            {
                int value = rng.Range(1, Sides);
                total += value;
                if (i > 0) text.Append(',');
                text.Append(value);
            }
            text.Append(']');
            if (Bonus > 0) text.Append('+').Append(Bonus);
            else if (Bonus < 0) text.Append(Bonus);
            text.Append('=').Append(total);
            return new DiceResult(total, text.ToString());
        }

        public override string ToString()
        {
            string s = Count + "к" + Sides;
            if (Bonus > 0) s += "+" + Bonus;
            else if (Bonus < 0) s += Bonus;
            return s;
        }
    }

    public static class Dice
    {
        public static int Roll(IRandomSource rng, int sides) => rng.Range(1, sides);

        public static D20Roll D20(IRandomSource rng, RollMode mode = RollMode.Normal)
        {
            int first = rng.Range(1, 20);
            int second = mode == RollMode.Normal ? 0 : rng.Range(1, 20);
            return new D20Roll(first, second, mode);
        }

        /// <summary>Преимущество и помеха взаимно отменяются.</summary>
        public static RollMode Combine(bool advantage, bool disadvantage)
        {
            if (advantage && !disadvantage) return RollMode.Advantage;
            if (disadvantage && !advantage) return RollMode.Disadvantage;
            return RollMode.Normal;
        }
    }
}
