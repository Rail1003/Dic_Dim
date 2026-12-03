using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DiceAndDimensions
{
    public sealed class UiPanel : MonoBehaviour
    {
        public static readonly List<UiPanel> Open = new List<UiPanel>();

        [Serializable]
        public struct TextField
        {
            public string Id;
            public TextMeshPro Label;
        }

        public string ScreenId;
        public TextField[] Fields = Array.Empty<TextField>();

        public UiButton Bind(string id, Action clicked)
        {
            foreach (var button in GetComponentsInChildren<UiButton>(true))
            {
                if (button.ActionId != id) continue;
                button.Clicked = clicked;
                return button;
            }
            return null;
        }

        public void SetText(string id, string value)
        {
            foreach (var field in Fields)
                if (field.Id == id && field.Label != null) field.Label.text = value;
        }

        public void Show()
        {
            foreach (var button in GetComponentsInChildren<UiButton>(true)) button.ResetState();
            gameObject.SetActive(true);
            if (!Open.Contains(this)) Open.Add(this);
        }

        public void Close()
        {
            Open.Remove(this);
            gameObject.SetActive(false);
        }

        void OnDisable() => Open.Remove(this);

        public static void CloseAll()
        {
            for (int i = Open.Count - 1; i >= 0; i--) Open[i].Close();
        }
    }
}
