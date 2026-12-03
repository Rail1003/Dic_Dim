using System;
using TMPro;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>Кнопка объёмной панели: нажимается лучом от руки с курком или пальцем виртуальной руки.</summary>
    public sealed class UiButton : MonoBehaviour
    {
        static readonly Color Hover = new Color(0.55f, 0.25f, 0.1f);
        static readonly Color Chosen = new Color(0.75f, 0.45f, 0.1f);
        static readonly Color Disabled = new Color(0.13f, 0.12f, 0.12f);

        public string ActionId;
        public UnityEngine.Events.UnityEvent OnPress;
        public TextMeshPro Label;
        public BoxCollider Box;
        public Renderer Background;
        public Action Clicked;

        MaterialPropertyBlock _colors;
        bool _hover, _selected, _interactable = true;
        int _hoverFrame;

        public bool Selected
        {
            get => _selected;
            set { _selected = value; Refresh(); }
        }

        public bool Interactable
        {
            get => _interactable;
            set { _interactable = value; Refresh(); }
        }

        public void ResetState()
        {
            Clicked = null;
            _hover = _selected = false;
            _interactable = true;
            if (Background != null) Background.SetPropertyBlock(null);
            if (Label != null && _hasLabelColor) Label.color = _labelColor;
        }

        Color _labelColor;
        bool _hasLabelColor;

        public void MarkHover()
        {
            _hoverFrame = Time.frameCount;
            if (_hover) return;
            _hover = true;
            Refresh();
        }

        void LateUpdate()
        {
            if (!_hover || Time.frameCount - _hoverFrame <= 1) return;
            _hover = false;
            Refresh();
        }

        public void Click()
        {
            if (!_interactable) return;
            Sfx.At("click", transform.position);
            Clicked?.Invoke();
            OnPress?.Invoke();
        }

        void Refresh()
        {
            if (!_hasLabelColor && Label != null)
            {
                _labelColor = Label.color;
                _hasLabelColor = true;
            }
            if (Background != null)
            {
                if (_interactable && !_selected && !_hover) Background.SetPropertyBlock(null);
                else
                {
                    _colors ??= new MaterialPropertyBlock();
                    var color = !_interactable ? Disabled : _selected ? Chosen : Hover;
                    _colors.SetColor("_BaseColor", color);
                    _colors.SetColor("_Color", color);
                    Background.SetPropertyBlock(_colors);
                }
            }
            if (Label != null) Label.color = _interactable ? _labelColor : Color.gray;
        }
    }
}
