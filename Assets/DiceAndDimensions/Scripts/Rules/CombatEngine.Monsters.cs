namespace DiceAndDimensions.Rules
{
    public sealed class MonsterSpellResult
    {
        public bool Cast;
        public bool Hit;
        public bool Saved;
        public int Damage;
    }

    public sealed partial class CombatEngine
    {
        /// <summary>
        /// Атака противника в его ход: к20 + бонус атаки против КД игрока. Если в момент замаха
        /// игрок подставил щит, его КД против этой атаки растёт на 2.
        /// </summary>
        public AttackResult MonsterAttack(Monster monster, MonsterAttackDef attack, bool shieldRaised)
        {
            if (monster == null || !monster.IsAlive || !Player.IsAlive || attack == null)
                return AttackResult.Deny(AttackDenied.InvalidTarget);
            if (Turns.Phase != TurnPhase.EnemyTurn) return AttackResult.Deny(AttackDenied.WrongPhase);

            return ResolveAttackOnPlayer(monster, attack.NameRu, attack.ToHit, attack.Damage, attack.DamageType, shieldRaised, true);
        }

        AttackResult ResolveAttackOnPlayer(Monster monster, string name, int toHit, DiceExpression damage,
            DamageType type, bool shieldRaised, bool weaponAttack)
        {
            var fighter = Fighter;
            bool block = shieldRaised && fighter != null && fighter.HasShield;
            int armorClass = Player.ArmorClass + (block ? Fighter.ShieldBlockBonus : 0);

            // Опутанный противник атакует с помехой; после «Удара по разуму» вычитает 1к6 из броска.
            var roll = Dice.D20(Rng, Dice.Combine(false, monster.Has(StatusKind.Restrained)));
            int penalty = monster.Has(StatusKind.MindStrike) ? Dice.Roll(Rng, 6) : 0;
            int total = roll.Natural + toHit - penalty;
            bool critical = roll.Natural == 20;
            bool hit = roll.Natural != 1 && (critical || total >= armorClass);

            var result = new AttackResult
            {
                Hit = hit, Critical = hit && critical, Natural = roll.Natural, Total = total,
                ArmorClass = armorClass, ShieldRaised = block
            };

            string head = monster.Name + ", " + name + ": " + roll.Describe() + " +" + toHit +
                          (penalty > 0 ? " −" + penalty + " (удар по разуму)" : "") + " = " + total +
                          " против КД " + armorClass + (block ? " (щит +" + Fighter.ShieldBlockBonus + ")" : "");

            if (!hit)
            {
                Publish(new CombatEvent
                {
                    Type = block ? CombatEventType.ShieldBlock : CombatEventType.EnemyAttackDeflected,
                    Source = monster, Target = Player, ActionName = name, Detail = head + " → промах"
                });
                return result;
            }

            var rolled = damage.Roll(Rng, critical);
            int amount = rolled.Total;
            string resistance = "";
            if (weaponAttack && Player.Has(StatusKind.BladeWard) && DamageTypes.IsWeaponPhysical(type))
            {
                amount /= 2;
                resistance = ", «Защита от оружия» — половина (" + amount + ")";
            }

            result.Damage = amount;
            DamagePlayer(amount, type, monster,
                head + (critical ? " → КРИТ" : " → попадание") + ", урон " + rolled.Text + resistance, critical, name);
            return result;
        }

        /// <summary>
        /// Противник завершил сотворение заклинания (его не прервали «Контрзаклинанием»).
        /// Для заклинаний по области игровой слой сообщает, остался ли игрок в области.
        /// </summary>
        public MonsterSpellResult MonsterCastSpell(Monster monster, MonsterSpellDef spell, bool shieldRaised, bool playerInArea = true)
        {
            var result = new MonsterSpellResult();
            if (monster == null || !monster.IsAlive || !Player.IsAlive || spell == null || !monster.CanCast(spell)) return result;
            if (Turns.Phase != TurnPhase.EnemyTurn) return result;

            monster.SpendSpell(spell);
            result.Cast = true;
            Publish(new CombatEvent
            {
                Type = CombatEventType.EnemySpellCast, Source = monster, Target = Player, ActionName = spell.NameRu,
                Amount = spell.Circle, DamageType = spell.DamageType,
                Detail = monster.Name + " творит «" + spell.NameRu + "» (" + spell.Circle + "-й круг)"
            });

            switch (spell.Kind)
            {
                case MonsterSpellKind.RangedAttack:
                case MonsterSpellKind.MeleeAttack:
                {
                    var attack = ResolveAttackOnPlayer(monster, spell.NameRu, spell.ToHit, spell.Damage, spell.DamageType,
                        shieldRaised, false);
                    result.Hit = attack.Hit;
                    result.Damage = attack.Damage;
                    break;
                }

                case MonsterSpellKind.SaveOrNothing:
                {
                    bool saved = PlayerSave(spell.SaveAbility, spell.SaveDc, out string text);
                    result.Saved = saved;
                    string head = monster.Name + ", «" + spell.NameRu + "»: " + text;
                    if (saved)
                    {
                        Publish(new CombatEvent
                        {
                            Type = CombatEventType.PlayerSaveSucceeded, Source = monster, Target = Player,
                            ActionName = spell.NameRu, Detail = head + " → урона нет"
                        });
                    }
                    else
                    {
                        var rolled = spell.Damage.Roll(Rng);
                        result.Hit = true;
                        result.Damage = rolled.Total;
                        DamagePlayer(rolled.Total, spell.DamageType, monster, head + ", урон " + rolled.Text, false, spell.NameRu);
                    }
                    break;
                }

                case MonsterSpellKind.AreaSaveHalf:
                {
                    if (!playerInArea)
                    {
                        Publish(new CombatEvent
                        {
                            Type = CombatEventType.PlayerSaveSucceeded, Source = monster, Target = Player,
                            ActionName = spell.NameRu,
                            Detail = monster.Name + ", «" + spell.NameRu + "»: игрок вышел из области — урона нет"
                        });
                        result.Saved = true;
                        break;
                    }

                    bool saved = PlayerSave(spell.SaveAbility, spell.SaveDc, out string text);
                    var rolled = spell.Damage.Roll(Rng);
                    int amount = saved ? rolled.Total / 2 : rolled.Total;
                    result.Saved = saved;
                    result.Hit = true;
                    result.Damage = amount;
                    DamagePlayer(amount, spell.DamageType, monster,
                        monster.Name + ", «" + spell.NameRu + "»: " + text + ", урон " + rolled.Text + (saved ? " / 2 = " + amount : ""),
                        false, spell.NameRu);
                    break;
                }
            }

            return result;
        }

        /// <summary>
        /// Опутанный «Каменной дланью» противник тратит действие, чтобы вырваться:
        /// проверка Силы против Сл заклинаний волшебника. Возвращает true, если он свободен.
        /// </summary>
        public bool MonsterTryBreakFree(Monster monster)
        {
            if (monster == null || !monster.IsAlive || !monster.Has(StatusKind.Restrained)) return true;

            var wizard = Wizard;
            int dc = wizard != null ? wizard.SpellSaveDc : 13;
            var roll = Dice.D20(Rng);
            int penalty = monster.Has(StatusKind.MindStrike) ? Dice.Roll(Rng, 6) : 0;
            int modifier = monster.Abilities.Modifier(Ability.Strength);
            int total = roll.Natural + modifier - penalty;
            string text = monster.Name + " пытается вырваться: " + roll.Describe() + (modifier >= 0 ? " +" : " ") + modifier +
                          (penalty > 0 ? " −" + penalty : "") + " = " + total + " против Сл " + dc;

            if (total < dc)
            {
                Info(text + " → не удалось");
                return false;
            }

            monster.RemoveEffect(StatusKind.Restrained);
            Emit(CombatEventType.EnemyBrokeFree, monster, monster, text + " → вырвался");
            return true;
        }

        /// <summary>Конец хода противника: отложенный урон кислоты и истечение эффектов.</summary>
        public void EndMonsterTurn(Monster monster)
        {
            if (monster == null || !monster.IsAlive) return;

            var burn = monster.Get(StatusKind.AcidBurn);
            if (burn != null)
            {
                monster.RemoveEffect(StatusKind.AcidBurn);
                var rolled = new DiceExpression(burn.Value, 4).Roll(Rng);
                int dealt = ApplyMonsterDamage(monster, rolled.Total, DamageType.Acid, false, out bool fortitude, out string note);
                Publish(new CombatEvent
                {
                    Type = CombatEventType.StatusExpired, Source = Player, Target = monster, Status = StatusKind.AcidBurn,
                    Amount = dealt, DamageType = DamageType.Acid,
                    Detail = "«Кислотная бомба» дожигает " + monster.Name + ": урон " + rolled.Text + note + "; " + MonsterSummary(monster)
                });
                ReportMonsterCondition(monster, fortitude);
                if (!monster.IsAlive) return;
            }

            ReportExpired(monster, monster.TickEffects());
        }
    }
}
