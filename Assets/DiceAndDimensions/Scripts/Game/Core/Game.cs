using System;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Шина событий боя. Движок правил публикует в неё именованные события; слой обратной связи,
    /// противники и дебаг-оверлей подписаны. События заклинаний можно «захватить» и показать позже —
    /// когда снаряд долетит до цели.
    /// </summary>
    public sealed class EventBus : ICombatEventSink
    {
        List<CombatEvent> _capture;

        public event Action<CombatEvent> Published;

        public void Emit(CombatEvent combatEvent)
        {
            if (_capture != null) _capture.Add(combatEvent);
            else Published?.Invoke(combatEvent);
        }

        public void BeginCapture()
        {
            _capture = new List<CombatEvent>();
        }

        public List<CombatEvent> EndCapture()
        {
            var captured = _capture ?? new List<CombatEvent>();
            _capture = null;
            return captured;
        }

        public void Publish(List<CombatEvent> events)
        {
            foreach (var combatEvent in events) Published?.Invoke(combatEvent);
        }
    }

    /// <summary>Общий контекст игры: связывает слои, не привязывая их друг к другу напрямую.</summary>
    public static class Game
    {
        public static IXrPlatform Platform;
        public static PlayerRig Rig;
        public static RoomModel Room;
        public static SpawnMap Spawns;
        public static CombatEngine Engine;
        public static readonly EventBus Bus = new EventBus();
        public static readonly List<EnemyActor> Enemies = new List<EnemyActor>();

        public static TurnPhase Phase => Engine != null ? Engine.Turns.Phase : TurnPhase.None;
        public static float FloorY => Room != null ? Room.FloorY : 0f;

        /// <summary>Футы D&amp;D в метры реальной комнаты.</summary>
        public static float Feet(float feet) => feet * (Room != null ? Room.MetersPerFoot : 0.3048f);

        public static EnemyActor ActorOf(Combatant combatant)
        {
            foreach (var enemy in Enemies)
                if (enemy != null && enemy.Monster == combatant) return enemy;
            return null;
        }

        public static void Vibrate(HandSide side, float amplitude, float seconds)
        {
            if (Platform != null && GameSettings.Vibration > 0f)
                Platform.Vibrate(side, Mathf.Clamp01(amplitude * GameSettings.Vibration), seconds);
        }

        public static void VibrateBoth(float amplitude, float seconds)
        {
            Vibrate(HandSide.Left, amplitude, seconds);
            Vibrate(HandSide.Right, amplitude, seconds);
        }
    }
}
