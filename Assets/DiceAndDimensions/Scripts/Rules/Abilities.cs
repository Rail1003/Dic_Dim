using System;

namespace DiceAndDimensions.Rules
{
    public enum Ability { Strength, Dexterity, Constitution, Intelligence, Wisdom, Charisma }

    public enum DamageType
    {
        Slashing, Piercing, Bludgeoning,
        Fire, Cold, Lightning, Thunder, Acid, Poison,
        Necrotic, Radiant, Force, Psychic
    }

    public static class DamageTypes
    {
        /// <summary>Дробящий, колющий и рубящий урон — от него защищает «Защита от оружия».</summary>
        public static bool IsWeaponPhysical(DamageType type)
        {
            return type == DamageType.Slashing || type == DamageType.Piercing || type == DamageType.Bludgeoning;
        }

        public static string NameRu(DamageType type)
        {
            switch (type)
            {
                case DamageType.Slashing: return "рубящий";
                case DamageType.Piercing: return "колющий";
                case DamageType.Bludgeoning: return "дробящий";
                case DamageType.Fire: return "огонь";
                case DamageType.Cold: return "холод";
                case DamageType.Lightning: return "электричество";
                case DamageType.Thunder: return "звук";
                case DamageType.Acid: return "кислота";
                case DamageType.Poison: return "яд";
                case DamageType.Necrotic: return "некротический";
                case DamageType.Radiant: return "излучение";
                case DamageType.Force: return "силовое поле";
                case DamageType.Psychic: return "психический";
                default: return type.ToString();
            }
        }
    }

    public readonly struct AbilityScores
    {
        public readonly int Strength;
        public readonly int Dexterity;
        public readonly int Constitution;
        public readonly int Intelligence;
        public readonly int Wisdom;
        public readonly int Charisma;

        public AbilityScores(int strength, int dexterity, int constitution, int intelligence, int wisdom, int charisma)
        {
            Strength = strength;
            Dexterity = dexterity;
            Constitution = constitution;
            Intelligence = intelligence;
            Wisdom = wisdom;
            Charisma = charisma;
        }

        public int Score(Ability ability)
        {
            switch (ability)
            {
                case Ability.Strength: return Strength;
                case Ability.Dexterity: return Dexterity;
                case Ability.Constitution: return Constitution;
                case Ability.Intelligence: return Intelligence;
                case Ability.Wisdom: return Wisdom;
                default: return Charisma;
            }
        }

        public int Modifier(Ability ability) => ModifierOf(Score(ability));

        /// <summary>Модификатор D&amp;D: (значение − 10) / 2 с округлением вниз.</summary>
        public static int ModifierOf(int score) => (int)Math.Floor((score - 10) / 2.0);
    }
}
