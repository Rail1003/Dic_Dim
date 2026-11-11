using System;
using System.Collections;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Ведёт этап (GDD, разделы 3, 6 и 8): волны противников, смена времени действия игрока и хода
    /// противников, поведение врагов, фазы Мордрейна, спасброски от смерти.
    /// </summary>
    public sealed class CombatDirector : MonoBehaviour
    {
        public CombatEngine Engine { get; private set; }
        public StageDef Stage { get; private set; }
        public bool Running { get; private set; }

        public event Action StageCleared;
        public event Action PlayerDefeated;

        readonly System.Random _random = new System.Random();
        int _nextWave;
        bool _bossSpawned;
        int _bossTurn, _bossPhase;
        EnemyActor _boss;
        Coroutine _run;

        public static CombatDirector Create()
        {
            return new GameObject("DD Combat Director").AddComponent<CombatDirector>();
        }

        public void Begin(PlayerCharacter player, int stageNumber)
        {
            Stop();
            Stage = Campaign.Stage(stageNumber);
            Engine = new CombatEngine(player, new SeededRandom(), Game.Bus);
            Game.Engine = Engine;
            Engine.StartEncounter();
            _nextWave = 0;
            _bossSpawned = false;
            _bossTurn = 0;
            _bossPhase = 1;
            _boss = null;
            Running = true;
            _run = StartCoroutine(Run());
        }

        public void Stop()
        {
            if (_run != null) StopCoroutine(_run);
            _run = null;
            StopAllCoroutines();
            Running = false;
            if (Engine != null) Engine.StopCombat();
            foreach (var enemy in new List<EnemyActor>(Game.Enemies))
                if (enemy != null) Destroy(enemy.gameObject);
            Game.Enemies.Clear();
            if (ScreenEffects.Instance != null) ScreenEffects.Instance.SetDarkness(0f);
        }

        void Update()
        {
            if (!Running || Engine == null) return;
            Engine.Tick(Time.deltaTime);

            // Бить некого — не заставляем игрока ждать таймер.
            if (Engine.Turns.Phase == TurnPhase.PlayerAction && Engine.Turns.Round > 0 && TargetableCount() == 0)
                Engine.EndPlayerTurnEarly();
        }

        int TargetableCount()
        {
            int count = 0;
            foreach (var enemy in Game.Enemies)
                if (enemy != null && enemy.Targetable) count++;
            return count;
        }

        Vector3 PlayerFeet => Game.Rig.FloorPosition;

        // ------------------------------------------------------------------ ход этапа

        IEnumerator Run()
        {
            yield return new WaitForSeconds(1f);
            yield return SpawnWave();

            // Перед боем перед игроком появляется таймер на 6 секунд.
            Engine.BeginPlayerTurn();

            while (true)
            {
                while (Engine.Turns.Phase == TurnPhase.PlayerAction) yield return null;

                if (Engine.Turns.Phase == TurnPhase.EnemyTurn)
                {
                    bool cleared = false;
                    yield return EnemyTurn(result => cleared = result);
                    if (cleared) break;
                }

                if (Engine.Turns.Phase == TurnPhase.DeathSaves)
                {
                    bool alive = false;
                    yield return DeathSaves(result => alive = result);
                    if (!alive)
                    {
                        Running = false;
                        yield return new WaitForSeconds(1.5f);
                        PlayerDefeated?.Invoke();
                        yield break;
                    }
                    Engine.BeginPlayerTurn();
                    continue;
                }

                if (Engine.Turns.Phase == TurnPhase.EnemyTurn) Engine.FinishEnemyTurn();
                else if (Engine.Turns.Phase == TurnPhase.None) yield break;
            }

            Running = false;
            Engine.StopCombat();
            if (ScreenEffects.Instance != null) ScreenEffects.Instance.SetDarkness(0f);
            yield return new WaitForSeconds(1.2f);
            StageCleared?.Invoke();
        }

        // ------------------------------------------------------------------ появление

        IEnumerator SpawnWave()
        {
            var wave = Stage.Waves[_nextWave++];
            Engine.NotifyWaveStarted();
            yield return SpawnMonsters(wave.Monsters);
        }

        IEnumerator SpawnMonsters(IList<MonsterId> ids)
        {
            var actors = new List<EnemyActor>();
            var taken = new List<SpawnPoint>();
            foreach (var enemy in Game.Enemies)
                if (enemy != null && enemy.SpawnedAt != null && !enemy.Emerged) taken.Add(enemy.SpawnedAt);

            foreach (var id in ids)
            {
                var def = Bestiary.Get(id);
                var actor = EnemyActor.Create(Engine.AddMonster(def));
                var point = Game.Spawns.Choose(def.SpawnPreferences, PlayerFeet, Game.Rig.Head.forward, taken, _random);
                taken.Add(point);
                actors.Add(actor);
                StartCoroutine(actor.Emerge(point));
                // Враги выходят по одному.
                yield return new WaitForSeconds(0.6f);
            }

            float timeout = Time.time + 5f;
            while (Time.time < timeout && actors.Exists(a => a != null && !a.Emerged)) yield return null;
            yield return new WaitForSeconds(0.3f);
        }

        IEnumerator SpawnBoss()
        {
            _bossSpawned = true;
            Engine.NotifyWaveStarted();
            var def = Bestiary.Get(MonsterId.Mordrein);
            _boss = EnemyActor.Create(Engine.AddMonster(def));
            var point = Game.Spawns.Choose(def.SpawnPreferences, PlayerFeet, Vector3.zero, null, _random);
            yield return _boss.Emerge(point);
            yield return new WaitForSeconds(0.8f);
        }

        // ------------------------------------------------------------------ ход противников

        IEnumerator EnemyTurn(Action<bool> cleared)
        {
            int alive = Engine.AliveMonsters;
            bool wavesLeft = _nextWave < Stage.Waves.Length;

            // Кто действует в этот ход: только те, кто уже был в комнате. Появление — действие новых.
            var acting = new List<EnemyActor>();
            foreach (var enemy in Game.Enemies)
                if (enemy != null && enemy.Targetable) acting.Add(enemy);

            // Следующая группа появляется, когда предыдущая почти уничтожена.
            if (wavesLeft && alive <= Campaign.NextWaveWhenAliveAtMost &&
                alive + Stage.Waves[_nextWave].Monsters.Length <= Campaign.MaxMonstersInRoom)
            {
                yield return SpawnWave();
            }
            else if (alive == 0 && !wavesLeft)
            {
                if (Stage.HasBoss && !_bossSpawned)
                {
                    yield return SpawnBoss();
                }
                else
                {
                    cleared(true);
                    yield break;
                }
            }

            // Сначала все перемещаются одновременно, затем атакуют по очереди — так атаки хорошо читаются.
            var escaped = new HashSet<EnemyActor>();
            int moving = 0;
            foreach (var enemy in acting)
            {
                if (enemy == null || !enemy.Targetable) continue;
                if (enemy.Monster.Has(StatusKind.Restrained))
                {
                    // Опутанный тратит действие, чтобы вырваться.
                    bool free = Engine.MonsterTryBreakFree(enemy.Monster);
                    enemy.SetRestrained(!free);
                    escaped.Add(enemy);
                    continue;
                }

                if (enemy == _boss) continue;
                var destination = DesiredPosition(enemy);
                if (Vector3.Distance(destination, enemy.transform.position) < 0.15f) continue;
                moving++;
                StartCoroutine(MoveAndCount(enemy, destination, () => moving--));
            }

            float moveTimeout = Time.time + 4f;
            while (moving > 0 && Time.time < moveTimeout) yield return null;

            foreach (var enemy in acting)
            {
                if (Engine.Turns.Phase != TurnPhase.EnemyTurn) break;
                if (enemy == null || !enemy.Targetable) continue;

                if (!escaped.Contains(enemy))
                {
                    if (enemy == _boss) yield return BossAct(enemy);
                    else yield return Act(enemy);
                }

                if (enemy != null && enemy.Monster.IsAlive)
                {
                    Engine.EndMonsterTurn(enemy.Monster);
                    enemy.SetRestrained(enemy.Monster.Has(StatusKind.Restrained));
                }
                yield return new WaitForSeconds(0.25f);
            }

            cleared(false);
        }

        IEnumerator MoveAndCount(EnemyActor enemy, Vector3 destination, Action done)
        {
            var monster = enemy.Monster;
            // Запас хода: скорость D&D в футах, пересчитанная под комнату; замедленные проходят половину.
            float budget = monster.Def.SpeedFeet / 10f;
            if (monster.Has(StatusKind.Slowed)) budget *= 0.5f;
            float speed = monster.Def.Id == MonsterId.Ghoul ? 2f : monster.Def.SpeedFeet <= 20 ? 0.8f : 1.3f;
            yield return enemy.MoveTo(destination, budget, speed);
            done();
        }

        /// <summary>Рукопашные идут к игроку и останавливаются на дистанции атаки; дальнобойные держат дистанцию.</summary>
        Vector3 DesiredPosition(EnemyActor enemy)
        {
            var player = PlayerFeet;
            var fromPlayer = enemy.transform.position - player;
            fromPlayer.y = 0f;
            float distance = fromPlayer.magnitude;
            var direction = distance > 0.01f ? fromPlayer / distance : Vector3.forward;

            float wanted;
            if (enemy.Def.Role == MonsterRole.Melee) wanted = enemy.Reach * 0.85f;
            else if (distance < 1.8f) wanted = 2.6f;
            else if (distance > 3.6f) wanted = 3f;
            else return enemy.transform.position;

            var target = player + direction * wanted;
            var room = Game.Room;
            if (room != null && !room.Contains(target, 0.25f))
            {
                // Отступать некуда — враг не выталкивает бой к стенам.
                if (enemy.Def.Role != MonsterRole.Melee) return enemy.transform.position;
                target = player + direction * Mathf.Min(wanted, distance);
            }
            return RoomNavigation.Snap(target);
        }

        bool ShieldRaised(EnemyActor enemy)
        {
            var shield = Game.Rig.HeldShield;
            return shield != null && shield.Blocks(enemy.Center, Game.Rig.Chest);
        }

        float DistanceToPlayer(EnemyActor enemy)
        {
            var offset = enemy.transform.position - PlayerFeet;
            offset.y = 0f;
            return offset.magnitude;
        }

        IEnumerator Act(EnemyActor enemy)
        {
            var monster = enemy.Monster;
            var def = monster.Def;
            bool inReach = DistanceToPlayer(enemy) <= enemy.Reach + 0.3f;

            if (def.Role == MonsterRole.Caster)
            {
                MonsterSpellDef spell = null;
                if (inReach && monster.CanCast(Bestiary.InflictWounds)) spell = Bestiary.InflictWounds;
                else if (monster.CanCast(Bestiary.SacredFlame)) spell = Bestiary.SacredFlame;
                if (spell != null)
                {
                    yield return CastSpell(enemy, spell, 1.5f);
                    yield break;
                }
            }

            var ranged = def.RangedAttack;
            if (!inReach && ranged != null)
            {
                yield return enemy.WindUp(0.8f);
                if (!enemy.Targetable) yield break;
                var from = enemy.Center + Vector3.up * 0.2f;
                var to = Game.Rig.Chest;
                bool block = ShieldRaised(enemy);
                Vfx.Projectile(from, to, new Color(0.8f, 0.8f, 0.85f, 1f), 0.05f, 9f, null);
                yield return new WaitForSeconds(Vector3.Distance(from, to) / 9f);
                Engine.MonsterAttack(monster, ranged, block);
                yield break;
            }

            var melee = def.MeleeAttack;
            if (!inReach || melee == null) yield break;

            for (int i = 0; i < def.AttacksPerTurn; i++)
            {
                if (!enemy.Targetable || Engine.Turns.Phase != TurnPhase.EnemyTurn) yield break;
                yield return enemy.WindUp(0.9f);
                if (!enemy.Targetable) yield break;
                // Щит учитывается в момент удара: исход всё равно решает бросок к20 против КД.
                Engine.MonsterAttack(monster, melee, ShieldRaised(enemy));
                yield return new WaitForSeconds(0.35f);
            }
        }

        IEnumerator CastSpell(EnemyActor enemy, MonsterSpellDef spell, float seconds)
        {
            yield return enemy.CastWindUp(spell, seconds);
            if (enemy == null || !enemy.Targetable || enemy.CastInterrupted) yield break;
            if (Engine.Turns.Phase != TurnPhase.EnemyTurn) yield break;

            var color = PlayerCombat.ElementColor(spell.DamageType);
            var from = enemy.HeadPosition;
            var to = Game.Rig.Chest;
            if (spell.Kind == MonsterSpellKind.RangedAttack) Vfx.Beam(from, to, color, 0.04f, 0.35f);
            else Vfx.Burst(to + (from - to).normalized * 0.4f, color, 0.3f);
            Sfx.At("psychic", from, 0.8f, 0.7f);
            Engine.MonsterCastSpell(enemy.Monster, spell, ShieldRaised(enemy));
        }

        // ------------------------------------------------------------------ архилич Мордрейн

        /// <summary>
        /// Фазы (GDD, раздел 6): 1 — заклинания с дистанции и призыв скелетов; 2 — ниже половины хитов,
        /// телепорты и заклинания по области; 3 — при смерти, комната темнеет, свита призывается непрерывно.
        /// </summary>
        IEnumerator BossAct(EnemyActor boss)
        {
            _bossTurn++;
            float fraction = boss.Monster.Hp.Fraction;
            int phase = fraction < 0.25f ? 3 : fraction < 0.5f ? 2 : 1;
            if (phase != _bossPhase)
            {
                _bossPhase = phase;
                Sfx.At("boss", boss.HeadPosition, 1f, phase == 3 ? 0.8f : 1f);
                if (phase == 3 && ScreenEffects.Instance != null) ScreenEffects.Instance.SetDarkness(0.45f);
                yield return new WaitForSeconds(0.8f);
            }

            bool summon = phase == 3 || (phase == 1 && _bossTurn % 2 == 1);
            if (summon && Engine.AliveMonsters < Campaign.MaxMonstersInRoom - 1)
                yield return SpawnMonsters(new[] { MonsterId.Skeleton });

            if (phase == 2)
            {
                // Телепорт в дальнюю от игрока точку комнаты.
                SpawnPoint far = null;
                float farDistance = 0f;
                foreach (var point in Game.Spawns.Points)
                {
                    float distance = Vector3.Distance(point.Stand, PlayerFeet);
                    if (distance > farDistance && Vector3.Distance(point.Stand, boss.transform.position) > 0.8f)
                    {
                        farDistance = distance;
                        far = point;
                    }
                }
                if (far != null) boss.Teleport(far.Stand);
                yield return new WaitForSeconds(0.4f);
                yield return AreaSpell(boss, Bestiary.NecroticBurst);
                yield break;
            }

            if (DistanceToPlayer(boss) <= boss.Reach + 0.3f)
            {
                yield return boss.WindUp(1f);
                if (boss.Targetable) Engine.MonsterAttack(boss.Monster, boss.Def.MeleeAttack, ShieldRaised(boss));
                yield break;
            }

            yield return CastSpell(boss, Bestiary.WitheringRay, 1.6f);
        }

        /// <summary>Заклинание по области с предупреждением: игрок видит круг и успевает выйти из него.</summary>
        IEnumerator AreaSpell(EnemyActor boss, MonsterSpellDef spell)
        {
            const float radius = 1.1f;
            var center = PlayerFeet;
            // Круг смещён от центра комнаты, чтобы безопасный шаг вёл к середине, а не к стенам и мебели.
            if (Game.Room != null)
            {
                var outward = center - Game.Room.Center;
                outward.y = 0f;
                if (outward.sqrMagnitude > 0.01f) center += outward.normalized * 0.3f;
            }

            var color = PlayerCombat.ElementColor(spell.DamageType);
            var ring = Prim.Ring("Danger Zone", null, radius, 0.04f, color);
            ring.transform.position = center + Vector3.up * 0.03f;
            var fill = Prim.Quad("Danger Fill", ring.transform, Vector3.zero, Vector2.one * radius * 2f, Mat.Transparent(new Color(color.r, color.g, color.b, 0.25f)));
            fill.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            yield return boss.CastWindUp(spell, 2.2f);
            Destroy(ring.gameObject);
            if (boss == null || !boss.Targetable || boss.CastInterrupted || Engine.Turns.Phase != TurnPhase.EnemyTurn) yield break;

            var offset = PlayerFeet - center;
            offset.y = 0f;
            bool inside = offset.magnitude <= radius;
            Vfx.Burst(center + Vector3.up * 0.5f, color, radius, 0.6f);
            Sfx.At("explosion", center, 1f, 0.8f);
            Engine.MonsterCastSpell(boss.Monster, spell, false, inside);
        }

        // ------------------------------------------------------------------ спасброски от смерти

        /// <summary>
        /// Мир темнеет и затихает, слышно только сердцебиение (GDD, раздел 8). Три успеха —
        /// персонаж поднимается с минимумом хитов; три провала — поражение.
        /// </summary>
        IEnumerator DeathSaves(Action<bool> alive)
        {
            var effects = ScreenEffects.Instance;
            if (effects != null) effects.SetDarkness(0.88f);

            while (true)
            {
                yield return new WaitForSecondsRealtime(2.2f);
                var outcome = Engine.RollDeathSave();
                if (outcome == DeathSaveOutcome.Revived || outcome == DeathSaveOutcome.NotDying)
                {
                    if (effects != null) effects.SetDarkness(_bossPhase == 3 && _boss != null ? 0.45f : 0f);
                    yield return new WaitForSeconds(1f);
                    alive(true);
                    yield break;
                }
                if (outcome == DeathSaveOutcome.Dead)
                {
                    alive(false);
                    yield break;
                }
            }
        }
    }
}
