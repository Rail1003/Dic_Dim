using System;
using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    [Serializable]
    public sealed class EquipmentModels
    {
        public GameObject Dagger;
        public GameObject Longsword;
        public GameObject Greatsword;
        public GameObject Shield;
        public GameObject Grimoire;

        public GameObject Weapon(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Dagger: return Dagger;
                case WeaponId.Longsword: return Longsword;
                case WeaponId.Greatsword: return Greatsword;
                default: return null;
            }
        }

        public static float WeaponReach(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Dagger: return 0.26f;
                case WeaponId.Longsword: return 0.85f;
                default: return 1.2f;
            }
        }
    }
}
