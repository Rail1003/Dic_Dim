using System;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>Редактируемая модель кисти с весами кожи и накладками для трёх видов брони.</summary>
    public sealed class HandArmorVisual : MonoBehaviour
    {
        [SerializeField] SkinnedMeshRenderer skin;
        [SerializeField] Transform[] fingerBones;
        [SerializeField] Vector3[] curlAxes;
        [SerializeField] Material bare, leather, mail, plateLining;
        [SerializeField] GameObject leatherDetails, mailDetails, plateDetails;
        [SerializeField] GameObject[] fingerPlates;

        Quaternion[] _rest;

        public void SetStyle(GloveStyle style)
        {
            skin.sharedMaterial = style switch
            {
                GloveStyle.Leather => leather,
                GloveStyle.Mail => mail,
                GloveStyle.Plate => plateLining,
                _ => bare
            };
            leatherDetails.SetActive(style == GloveStyle.Leather);
            mailDetails.SetActive(style == GloveStyle.Mail);
            bool showPlate = style == GloveStyle.Plate;
            plateDetails.SetActive(showPlate);
            foreach (var plate in fingerPlates) plate.SetActive(showPlate);
        }

        public void Bend(float grip, float trigger)
        {
            _rest ??= Array.ConvertAll(fingerBones, bone => bone.localRotation);
            for (int finger = 0; finger < 5; finger++)
            {
                float curl = finger switch
                {
                    0 => Mathf.Max(trigger, grip * 0.25f),
                    4 => Mathf.Max(grip, trigger * 0.5f),
                    _ => grip
                };

                for (int segment = 0; segment < 3; segment++)
                {
                    int index = finger * 3 + segment;
                    float angle = finger == 4 ? (segment == 1 ? 26f : 17f)
                        : segment == 0 ? 34f : segment == 1 ? 45f : 23f;
                    fingerBones[index].localRotation = _rest[index] * Quaternion.AngleAxis(angle * curl, curlAxes[index]);
                }
            }
        }
    }
}

