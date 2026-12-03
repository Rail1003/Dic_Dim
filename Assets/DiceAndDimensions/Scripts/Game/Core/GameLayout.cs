using System;
using UnityEngine;

namespace DiceAndDimensions
{
    public sealed class GameLayout : MonoBehaviour
    {
        public SceneRoom TestRoom;
        public Transform Menus;
        public CombatDirector Combat;
        public PlayerRig Player;

        UiPanel[] _screens;
        Vector3 _menuOffset;
        Quaternion _menuRotation;

        public void Initialize()
        {
            _screens = Menus.GetComponentsInChildren<UiPanel>(true);
            _menuOffset = Menus.localPosition - Vector3.up * 1.6f;
            _menuRotation = Menus.localRotation;
            foreach (var panel in _screens) panel.Close();
            TestRoom.gameObject.SetActive(false);
        }

        public UiPanel Show(string id)
        {
            var head = Game.Platform.Head;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            var rotation = Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward : Vector3.forward);
            var origin = head.position;
            origin.y = Mathf.Max(origin.y, Game.FloorY + 1.02f);
            Menus.SetPositionAndRotation(origin + rotation * _menuOffset, rotation * _menuRotation);
            foreach (var panel in _screens)
            {
                if (panel.ScreenId != id) continue;
                panel.Show();
                return panel;
            }
            throw new InvalidOperationException("В сцене отсутствует экран " + id);
        }
    }
}
