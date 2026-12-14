using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>Геометрия тестовой комнаты в Scene задаёт границы навигации и места появления врагов.</summary>
    public sealed class SceneRoom : MonoBehaviour, IRoomSource
    {
        [Tooltip("Прямоугольный пол (Quad). Четыре угла задают игровую область.")]
        public Transform Floor;

        public RoomScanState State { get; private set; }
        public RoomModel Model { get; private set; }

        public void Load()
        {
            gameObject.SetActive(true);
            Model = Read();
            State = RoomScanState.Ready;
        }

        public System.Threading.Tasks.Task RequestSpaceSetupAsync() => System.Threading.Tasks.Task.CompletedTask;

        RoomModel Read()
        {
            var room = new RoomModel { Simulated = true, FloorY = Floor.position.y };
            room.CeilingY = room.FloorY + 2.6f;
            foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) })
                room.Outline.Add(Floor.TransformPoint(new Vector3(corner.x, corner.y, 0f) * 0.5f));

            foreach (var part in GetComponentsInChildren<SceneRoomPart>())
            {
                var t = part.transform;
                var size = t.lossyScale;
                var inward = -t.forward;
                switch (part.Kind)
                {
                    case RoomPartKind.Wall:
                        if (Vector3.Dot(inward, room.Center - t.position) < 0f) inward = -inward;
                        room.Walls.Add(new RoomWall { Center = t.position, Width = size.x, Height = size.y, Inward = inward });
                        room.CeilingY = t.position.y + size.y * 0.5f;
                        break;
                    case RoomPartKind.Door:
                    case RoomPartKind.Window:
                        var openings = part.Kind == RoomPartKind.Door ? room.Doors : room.Windows;
                        openings.Add(new RoomOpening { Center = t.position, Inward = inward, Width = size.x, Height = size.y });
                        break;
                    case RoomPartKind.Furniture:
                        room.Furniture.Add(new RoomFurniture { Kind = part.Furniture, Center = t.position, Rotation = t.rotation, Size = size });
                        break;
                }
            }
            return room;
        }
    }
}
