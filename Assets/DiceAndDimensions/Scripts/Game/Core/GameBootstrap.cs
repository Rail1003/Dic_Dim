using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Точка входа: этот компонент стоит в игровой сцене и запускает игру.
    /// Всё остальное (руки, меню, противники, эффекты) создаётся из кода.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        void Start()
        {
            if (FindAnyObjectByType<GameManager>() == null) GameManager.Create();
        }
    }
}
