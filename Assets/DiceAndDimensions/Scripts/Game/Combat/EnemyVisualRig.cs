using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>Редактируемые привязки костей импортированного противника.</summary>
    public sealed class EnemyVisualRig : MonoBehaviour
    {
        public Animator Animator;
        public Transform LeftArm;
        public Transform RightArm;
        public Transform LeftForearm;
        public Transform RightForearm;
        public Transform LeftThigh;
        public Transform RightThigh;
        public float AuthoringHeight;
        public bool LowerRestArms;

        Transform[] _bones;
        Quaternion[] _rest;
        Quaternion[] _beforePose;
        bool _posed;

        void CachePose()
        {
            _bones = new[] { LeftArm, RightArm, LeftForearm, RightForearm, LeftThigh, RightThigh };
            _rest = new Quaternion[_bones.Length];
            _beforePose = new Quaternion[_bones.Length];
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i] != null) _rest[i] = _bones[i].localRotation;
        }

        public void ClearPose()
        {
            if (!_posed) return;
            for (int i = 0; i < _bones.Length; i++)
                if (_bones[i] != null) _bones[i].localRotation = _beforePose[i];
            _posed = false;
        }

        public void SetPose(bool animated, float step, float windup, float strike, float cast, float dodge)
        {
            if (_bones == null) CachePose();
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] == null) continue;
                if (!animated) _bones[i].localRotation = _rest[i];
                _beforePose[i] = _bones[i].localRotation;
            }
            _posed = true;

            // Оси берутся от нормализованного префаба. У каждой модели свои локальные оси костей.
            float lowerArms = !animated && LowerRestArms ? 67f : 0f;
            float swing = step * 25f;
            Rotate(LeftArm, lowerArms, swing * 0.6f - 68f * cast);
            Rotate(RightArm, -lowerArms, -swing * 0.6f - 86f * windup + 50f * strike - 70f * cast - 30f * dodge);
            Rotate(LeftForearm, 0f, -24f * cast);
            Rotate(RightForearm, 0f, -38f * windup - 24f * cast);
            Rotate(LeftThigh, 0f, swing);
            Rotate(RightThigh, 0f, -swing);
        }

        void Rotate(Transform bone, float roll, float pitch)
        {
            if (bone == null || (Mathf.Approximately(roll, 0f) && Mathf.Approximately(pitch, 0f))) return;
            bone.rotation = Quaternion.AngleAxis(pitch, transform.right) *
                            Quaternion.AngleAxis(roll, transform.forward) * bone.rotation;
        }
    }
}
