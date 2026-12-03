using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>Точка входа для сцен без заранее размещённого GameManager.</summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        void Start()
        {
            if (FindAnyObjectByType<GameManager>() == null) gameObject.AddComponent<GameManager>();
        }
    }
}
