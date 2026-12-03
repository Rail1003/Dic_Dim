using UnityEngine;

namespace DiceAndDimensions
{
    public enum RoomPartKind { Wall, Door, Window, Furniture }

    public sealed class SceneRoomPart : MonoBehaviour
    {
        public RoomPartKind Kind;
        public FurnitureKind Furniture = FurnitureKind.Table;
    }
}
