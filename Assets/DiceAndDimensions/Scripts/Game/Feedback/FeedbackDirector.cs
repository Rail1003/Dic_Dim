using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Слой обратной связи (GDD, раздел 3, «Таблица событий и отклика»): переводит события движка
    /// правил в то, что игрок видит, слышит и чувствует. Цифр здесь нет — каждому числовому порогу
    /// соответствует однозначный сигнал.
    /// </summary>
    public sealed class FeedbackDirector : MonoBehaviour
    {
        static readonly Color BoneColor = new Color(0.95f, 0.93f, 0.85f, 1f);
        static readonly Color SparkColor = new Color(1f, 0.85f, 0.5f, 1f);

        public static FeedbackDirector Create()
        {
            var feedback = new GameObject("DD Feedback").AddComponent<FeedbackDirector>();
            Game.Bus.Published += feedback.Handle;
            return feedback;
        }

        void OnDestroy()
        {
            Game.Bus.Published -= Handle;
        }

        void Update()
        {
            var effects = ScreenEffects.Instance;
            var engine = Game.Engine;
            var rig = Game.Rig;
            if (engine == null || rig == null)
            {
                if (effects != null) effects.SetWounded(0f);
                Sfx.Heartbeat(0f);
                Sfx.Muffle(0f);
                return;
            }

            var player = engine.Player;
            bool down = engine.Turns.Phase == TurnPhase.DeathSaves;
            bool wounded = player.IsBadlyWounded;

            // Игрок тяжело ранен: пульсирующая виньетка, стук сердца, приглушённый звук окружения.
            if (effects != null) effects.SetWounded(wounded ? 1f : 0f);
            if (down) Sfx.Heartbeat(1f, 0.75f + 0.15f * (engine.DeathSaveSuccesses - engine.DeathSaveFailures));
            else Sfx.Heartbeat(wounded ? 0.9f : 0f, 1.25f);
            Sfx.Muffle(down ? 1f : wounded ? 0.6f : 0f);

            // Временные хиты: мерцающая аура вокруг рук.
            bool aura = player.Hp.Temporary > 0;
            var auraColor = player is Fighter ? new Color(1f, 0.45f, 0.15f) : new Color(0.45f, 0.2f, 0.7f);
            if (player.Has(StatusKind.BladeWard) || player.Has(StatusKind.ShieldSpell))
            {
                aura = true;
                auraColor = new Color(0.5f, 0.8f, 1f);
            }
            rig.Left.SetAura(auraColor, aura ? 0.35f : 0f);
            rig.Right.SetAura(auraColor, aura ? 0.35f : 0f);
        }

        void Handle(CombatEvent e)
        {
            var targetActor = Game.ActorOf(e.Target);
            var sourceActor = Game.ActorOf(e.Source);
            var rig = Game.Rig;
            var effects = ScreenEffects.Instance;
            bool weapon = e.Spell == null;

            switch (e.Type)
            {
                // Клинок «входит» в цель, враг вздрагивает и отшатывается, плотный звук, короткая отдача.
                case CombatEventType.AttackHit:
                {
                    var point = HitPoint(targetActor, weapon);
                    if (targetActor != null) targetActor.Flinch(0.8f);
                    Sfx.At("hit", point);
                    Vfx.Sparks(point, TargetIsUndead(e) ? BoneColor : new Color(0.6f, 0.05f, 0.05f, 1f), 6, 1.5f);
                    if (weapon) Game.Vibrate(PlayerCombat.LastContactHand, 0.55f, 0.07f);
                    else Vfx.Burst(point, PlayerCombat.ElementColor(e.DamageType), 0.22f, 0.25f);
                    break;
                }

                // Оружие отскакивает от брони или щита врага, враг парирует; звон металла, слабый глухой толчок.
                case CombatEventType.AttackMiss:
                {
                    var point = HitPoint(targetActor, weapon);
                    if (targetActor != null) targetActor.Parry();
                    Sfx.At(weapon ? "clang" : "deflect", point, weapon ? 1f : 0.6f);
                    Vfx.Sparks(point, SparkColor, 4, 2f, 0.015f);
                    if (weapon) Game.Vibrate(PlayerCombat.LastContactHand, 0.2f, 0.05f);
                    break;
                }

                // Короткое замедление времени, вспышка, усиленный звук и самая сильная вибрация.
                case CombatEventType.AttackCritical:
                {
                    var point = HitPoint(targetActor, weapon);
                    if (targetActor != null) targetActor.Flinch(1.6f);
                    Sfx.At("crit", point);
                    Vfx.Sparks(point, SparkColor, 18, 3f, 0.03f);
                    Vfx.Burst(point, new Color(1f, 0.95f, 0.8f, 0.9f), 0.4f, 0.3f);
                    if (effects != null) effects.CriticalMoment();
                    if (weapon) Game.Vibrate(PlayerCombat.LastContactHand, 1f, 0.25f);
                    else Game.VibrateBoth(0.6f, 0.15f);
                    break;
                }

                case CombatEventType.EnemyWounded:
                    if (targetActor != null) targetActor.SetWounded();
                    break;

                case CombatEventType.EnemyNearDeath:
                    if (targetActor != null) targetActor.SetNearDeath();
                    break;

                case CombatEventType.EnemyDied:
                    if (targetActor != null) targetActor.Die();
                    break;

                case CombatEventType.EnemyRoseAgain:
                    if (targetActor != null)
                    {
                        targetActor.RiseAgain();
                        Sfx.At("scrape", targetActor.Center);
                    }
                    break;

                // Враг частично уворачивается или закрывается, эффект на нём заметно слабее.
                case CombatEventType.EnemySaveSucceeded:
                    if (targetActor != null)
                    {
                        targetActor.Parry();
                        targetActor.Flinch(0.3f);
                        Vfx.Burst(targetActor.Center, PlayerCombat.ElementColor(e.DamageType), 0.15f, 0.2f);
                    }
                    break;

                case CombatEventType.EnemySaveFailed:
                    if (targetActor != null)
                    {
                        targetActor.Flinch(1.1f);
                        targetActor.Tint(PlayerCombat.ElementColor(e.DamageType), 0.6f);
                        Vfx.Burst(targetActor.Center, PlayerCombat.ElementColor(e.DamageType), 0.4f, 0.35f);
                        Sfx.At("hit", targetActor.Center, 0.8f);
                        if (e.Spell == SpellId.StoneHand) targetActor.SetRestrained(targetActor.Monster.Has(StatusKind.Restrained));
                    }
                    break;

                case CombatEventType.EnemyBrokeFree:
                    if (sourceActor != null)
                    {
                        sourceActor.SetRestrained(false);
                        Vfx.Sparks(sourceActor.transform.position + Vector3.up * 0.4f, new Color(0.5f, 0.47f, 0.44f, 1f), 12, 2f, 0.06f);
                        Sfx.At("stone", sourceActor.Center);
                    }
                    break;

                case CombatEventType.StatusApplied:
                    if (targetActor != null)
                    {
                        if (e.Status == StatusKind.Slowed) targetActor.Tint(new Color(0.6f, 0.85f, 1f), 5f);
                        if (e.Status == StatusKind.TrueStrikeMark) targetActor.SetMarked(true);
                    }
                    else if (e.Status == StatusKind.BladeWard && rig != null)
                    {
                        rig.Left.PulseAura(new Color(0.5f, 0.8f, 1f));
                        rig.Right.PulseAura(new Color(0.5f, 0.8f, 1f));
                    }
                    break;

                case CombatEventType.StatusExpired:
                    if (targetActor != null)
                    {
                        if (e.Status == StatusKind.TrueStrikeMark) targetActor.SetMarked(false);
                        if (e.Status == StatusKind.AcidBurn)
                        {
                            targetActor.Flinch(0.8f);
                            targetActor.Tint(PlayerCombat.ElementColor(DamageType.Acid), 0.6f);
                            Sfx.At("acid", targetActor.Center);
                        }
                    }
                    break;

                case CombatEventType.ConcentrationEnded:
                    if (targetActor != null)
                    {
                        targetActor.SetRestrained(false);
                        targetActor.SetMarked(false);
                    }
                    Sfx.Flat("fizzle", 0.4f);
                    break;

                // Удар со звоном соскальзывает с доспеха, искры — игрок понимает, что броня держит.
                case CombatEventType.EnemyAttackDeflected:
                {
                    var point = AttackPoint(sourceActor, rig);
                    Sfx.At("deflect", point);
                    Vfx.Sparks(point, SparkColor, 8, 2.2f, 0.018f);
                    Game.VibrateBoth(0.25f, 0.05f);
                    break;
                }

                // Поднятый навстречу удару щит: удар со звоном уходит в щит, короткий толчок в контроллер.
                case CombatEventType.ShieldBlock:
                {
                    var shield = rig != null ? rig.HeldShield : null;
                    var point = shield != null ? shield.transform.position : AttackPoint(sourceActor, rig);
                    Sfx.At("block", point);
                    Vfx.Sparks(point, SparkColor, 10, 2.4f, 0.02f);
                    if (shield != null && shield.Holder != null) Game.Vibrate(shield.Holder.Side, 0.65f, 0.09f);
                    break;
                }

                // Красная вспышка по краю поля зрения со стороны удара, толчок в контроллер, звук удара.
                case CombatEventType.PlayerDamaged:
                {
                    var from = sourceActor != null ? sourceActor.Center : (rig != null ? rig.Head.position + rig.Head.forward : Vector3.zero);
                    float strength = e.Amount <= 0 ? 0.3f : e.Critical ? 1f : 0.75f;
                    if (effects != null) effects.HitFlash(from, strength);
                    Sfx.Flat("hurt", strength);
                    Game.VibrateBoth(strength * 0.85f, 0.15f);
                    break;
                }

                case CombatEventType.PlayerSaveSucceeded:
                    Sfx.Flat("deflect", 0.5f);
                    break;

                // Тёплое свечение по рукам, виньетка ослабевает, сердцебиение успокаивается.
                case CombatEventType.PlayerHealed:
                case CombatEventType.PlayerRevived:
                    if (effects != null) effects.HealGlow();
                    if (rig != null)
                    {
                        rig.Left.PulseAura(new Color(1f, 0.8f, 0.4f));
                        rig.Right.PulseAura(new Color(1f, 0.8f, 0.4f));
                    }
                    Sfx.Flat("heal");
                    break;

                case CombatEventType.TemporaryHitPointsGained:
                    Sfx.Flat("aura");
                    break;

                // Когда временные хиты кончаются — короткий «треск» ауры.
                case CombatEventType.TemporaryHitPointsLost:
                    Sfx.Flat("crack");
                    Game.VibrateBoth(0.3f, 0.06f);
                    break;

                case CombatEventType.SpellCast:
                    if (e.Spell == SpellId.Shield && rig != null)
                    {
                        // Перед игроком вспыхивает прозрачная плоскость.
                        var position = rig.Head.position + Vector3.ProjectOnPlane(rig.Head.forward, Vector3.up).normalized * 0.55f + Vector3.down * 0.15f;
                        Vfx.Burst(position, new Color(0.5f, 0.8f, 1f, 0.5f), 0.45f, 0.6f);
                        Sfx.Flat("aura");
                    }
                    break;

                case CombatEventType.SkillUsed:
                    Sfx.Flat(e.Skill == FighterSkill.ActionSurge ? "surge" : "skill");
                    Game.VibrateBoth(0.4f, 0.1f);
                    if (e.Skill == FighterSkill.Adrenaline && rig != null)
                    {
                        rig.Left.PulseAura(new Color(1f, 0.3f, 0.15f));
                        rig.Right.PulseAura(new Color(1f, 0.3f, 0.15f));
                    }
                    break;

                case CombatEventType.SkillUnavailable:
                    Sfx.Flat("tap", 0.6f);
                    break;

                case CombatEventType.PlayerTurnStarted:
                    Sfx.Flat("turn_player", 0.8f);
                    break;

                case CombatEventType.EnemyTurnStarted:
                    Sfx.Flat("turn_enemy", 0.8f);
                    break;

                case CombatEventType.ActionSurgeStarted:
                    Sfx.Flat("surge");
                    Game.VibrateBoth(0.6f, 0.2f);
                    break;

                // Удары сердца то крепнут, то затухают.
                case CombatEventType.DeathSaveSuccess:
                    Sfx.Flat("heartbeat", 1f, 1.15f);
                    break;

                case CombatEventType.DeathSaveFailure:
                    Sfx.Flat("heartbeat", 0.45f, 0.7f);
                    break;

                case CombatEventType.PlayerDied:
                    Sfx.Flat("defeat");
                    break;

                case CombatEventType.LevelUp:
                    Sfx.Flat("levelup");
                    break;
            }
        }

        static bool TargetIsUndead(CombatEvent e)
        {
            return e.Target is Monster monster && monster.Def.Undead;
        }

        static Vector3 HitPoint(EnemyActor actor, bool weapon)
        {
            if (weapon) return PlayerCombat.LastContactPoint;
            return actor != null ? actor.Center : Vector3.zero;
        }

        /// <summary>Точка у тела игрока со стороны атакующего.</summary>
        static Vector3 AttackPoint(EnemyActor source, PlayerRig rig)
        {
            if (rig == null) return Vector3.zero;
            var chest = rig.Chest;
            if (source == null) return chest + rig.BodyForward * 0.3f;
            return chest + (source.Center - chest).normalized * 0.3f;
        }
    }
}
