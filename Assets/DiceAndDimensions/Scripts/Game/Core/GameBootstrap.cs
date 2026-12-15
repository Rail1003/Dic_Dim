using UnityEngine;

namespace DiceAndDimensions
{
    public sealed class GameBootstrap : MonoBehaviour
    {
        void Start()
        {
            if (FindAnyObjectByType<GameManager>() == null) gameObject.AddComponent<GameManager>();
        }
    }
}
