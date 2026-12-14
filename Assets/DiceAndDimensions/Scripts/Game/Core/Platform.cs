using System;
using System.Collections.Generic;
using DiceAndDimensions.Rules;
using UnityEngine;

namespace DiceAndDimensions
{
    public enum HandSide { Left, Right }

    /// <summary>Состояние контроллера за кадр. Поза — в мировых координатах.</summary>
    public struct HandState
    {
        public bool Tracked;
        public Vector3 Position;
        public Quaternion Rotation;
        /// <summary>Хват: 0…1.</summary>
        public float Grip;
        /// <summary>Курок: 0…1.</summary>
        public float Trigger;
        public Vector2 Stick;
        public bool PrimaryButton;
        public bool SecondaryButton;
    }

    /// <summary>
    /// Входной слой (GDD, раздел 10): всё, что игре нужно от гарнитуры и контроллеров.
    /// Реализация для Quest 3 через Link — <c>MetaXrPlatform</c> (Meta XR Core SDK); без подключённой
    /// гарнитуры — <c>DesktopPlatform</c> с мышью и клавиатурой. Остальной код о SDK не знает.
    /// </summary>
    public interface IXrPlatform
    {
        string Name { get; }
        Transform Head { get; }
        HandState GetHand(HandSide side);
        void Vibrate(HandSide side, float amplitude, float seconds);
        /// <summary>Видит ли игрок настоящую комнату (passthrough). Если нет — игра рисует её модель.</summary>
        bool SeesRealRoom { get; }
    }

    public enum RoomScanState { Loading, Ready, NoPermission, NotScanned, Failed, WaitingPermission, NotLocated }

    public enum FurnitureKind { Table, Couch, Bed, Storage, Other }

    public sealed class RoomOpening
    {
        /// <summary>Центр проёма на стене.</summary>
        public Vector3 Center;
        /// <summary>Нормаль, направленная внутрь комнаты.</summary>
        public Vector3 Inward;
        public float Width;
        public float Height;
    }

    public sealed class RoomFurniture
    {
        public FurnitureKind Kind;
        public Vector3 Center;
        public Quaternion Rotation;
        public Vector3 Size;
    }

    public sealed class RoomWall
    {
        public Vector3 Center;
        public Vector3 Inward;
        public float Width;
        public float Height;
    }

    /// <summary>
    /// Модель комнаты, прочитанная из системной настройки пространства (GDD, раздел 5):
    /// пол, стены, двери, окна и мебель. Не зависит от того, каким SDK она получена.
    /// </summary>
    public sealed class RoomModel
    {
        public float FloorY;
        public float CeilingY = 2.5f;
        /// <summary>Контур пола по часовой или против часовой стрелки, в мировых координатах.</summary>
        public readonly List<Vector3> Outline = new List<Vector3>();
        public readonly List<RoomWall> Walls = new List<RoomWall>();
        public readonly List<RoomOpening> Doors = new List<RoomOpening>();
        public readonly List<RoomOpening> Windows = new List<RoomOpening>();
        public readonly List<RoomFurniture> Furniture = new List<RoomFurniture>();
        /// <summary>Модель построена не по настоящей комнате, а как тестовая.</summary>
        public bool Simulated;

        public Vector3 Center
        {
            get
            {
                if (Outline.Count == 0) return new Vector3(0f, FloorY, 0f);
                var sum = Vector3.zero;
                foreach (var point in Outline) sum += point;
                sum /= Outline.Count;
                sum.y = FloorY;
                return sum;
            }
        }

        /// <summary>Меньший из размеров комнаты по горизонтали.</summary>
        public float MinDimension
        {
            get
            {
                if (Outline.Count < 3) return 3f;
                var bounds = new Bounds(Outline[0], Vector3.zero);
                foreach (var point in Outline) bounds.Encapsulate(point);
                return Mathf.Max(1.5f, Mathf.Min(bounds.size.x, bounds.size.z));
            }
        }

        public bool Contains(Vector3 position, float margin = 0f)
        {
            int count = Outline.Count;
            if (count < 3) return true;
            bool inside = false;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                var a = Outline[i];
                var b = Outline[j];
                if ((a.z > position.z) != (b.z > position.z) &&
                    position.x < (b.x - a.x) * (position.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
            }
            if (!inside || margin <= 0f) return inside;

            for (int i = 0, j = count - 1; i < count; j = i++)
                if (DistanceToSegment(position, Outline[i], Outline[j]) < margin) return false;
            return true;
        }

        public bool InsideFurniture(Vector3 position, float margin)
        {
            foreach (var item in Furniture)
            {
                var local = Quaternion.Inverse(item.Rotation) * (position - item.Center);
                if (Mathf.Abs(local.x) < item.Size.x * 0.5f + margin && Mathf.Abs(local.z) < item.Size.z * 0.5f + margin) return true;
            }
            return false;
        }

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0f;
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector3.Distance(p, a + ab * t);
        }

        /// <summary>
        /// Масштаб дистанций (GDD, раздел 5): футы D&amp;D пересчитываются под реальную комнату так,
        /// чтобы радиус «Огненного шара» (20 футов) не превышал примерно половины комнаты.
        /// </summary>
        public float MetersPerFoot => Mathf.Min(0.3048f, MinDimension * 0.5f / 20f);
    }

    /// <summary>Слой комнаты: откуда берётся <see cref="RoomModel"/>.</summary>
    public interface IRoomSource
    {
        RoomScanState State { get; }
        RoomModel Model { get; }
        /// <summary>Начать или повторить загрузку модели комнаты.</summary>
        void Load();
        /// <summary>Открыть системную настройку пространства Quest.</summary>
        System.Threading.Tasks.Task RequestSpaceSetupAsync();
    }

    /// <summary>Тестовая комната 4 × 4 м с дверью, окном и столом — для редактора и на случай отказа от сканирования.</summary>
    public sealed class SimulatedRoomSource : IRoomSource
    {
        public RoomScanState State { get; private set; } = RoomScanState.Loading;
        public RoomModel Model { get; private set; }

        public void Load()
        {
            Model = Build(Vector3.zero, 0f);
            State = RoomScanState.Ready;
        }

        public System.Threading.Tasks.Task RequestSpaceSetupAsync() => System.Threading.Tasks.Task.CompletedTask;

        public static RoomModel Build(Vector3 center, float floorY)
        {
            const float half = 2f;
            var model = new RoomModel { FloorY = floorY, CeilingY = floorY + 2.6f, Simulated = true };
            center.y = floorY;
            var corners = new[]
            {
                center + new Vector3(-half, 0, -half), center + new Vector3(-half, 0, half),
                center + new Vector3(half, 0, half), center + new Vector3(half, 0, -half)
            };
            model.Outline.AddRange(corners);
            for (int i = 0; i < 4; i++)
            {
                var a = corners[i];
                var b = corners[(i + 1) % 4];
                var mid = (a + b) * 0.5f;
                var inward = (center - mid).normalized;
                model.Walls.Add(new RoomWall { Center = mid + Vector3.up * 1.3f, Inward = inward, Width = Vector3.Distance(a, b), Height = 2.6f });
            }
            model.Doors.Add(new RoomOpening { Center = center + new Vector3(0.6f, 1f, half), Inward = Vector3.back, Width = 0.9f, Height = 2f });
            model.Windows.Add(new RoomOpening { Center = center + new Vector3(-half, 1.4f, 0.3f), Inward = Vector3.right, Width = 1.2f, Height = 1.1f });
            model.Furniture.Add(new RoomFurniture
            {
                Kind = FurnitureKind.Table, Center = center + new Vector3(1.3f, 0.38f, -1.3f),
                Rotation = Quaternion.identity, Size = new Vector3(1.0f, 0.76f, 0.7f)
            });
            return model;
        }
    }

    /// <summary>Точка появления противника (GDD, раздел 5).</summary>
    public sealed class SpawnPoint
    {
        public SpawnKind Kind;
        /// <summary>Откуда противник появляется (центр проёма, угол, трещина в полу).</summary>
        public Vector3 Origin;
        /// <summary>Куда он выходит и где встаёт на пол.</summary>
        public Vector3 Stand;
        /// <summary>Направление выхода, по горизонтали.</summary>
        public Vector3 Facing;
        public float Width = 1f;
        public float Height = 2f;
    }

    /// <summary>Карта точек появления, построенная по модели комнаты.</summary>
    public sealed class SpawnMap
    {
        /// <summary>Минимальная дистанция от игрока до точки появления — враг не возникает вплотную.</summary>
        public const float MinDistanceToPlayer = 1.5f;

        public readonly List<SpawnPoint> Points = new List<SpawnPoint>();
        readonly RoomModel _room;

        public SpawnMap(RoomModel room)
        {
            _room = room;
            float floor = room.FloorY;

            foreach (var door in room.Doors)
                Add(SpawnKind.Door, door.Center, door.Center + door.Inward * 0.7f, door.Inward, door.Width, door.Height);

            foreach (var window in room.Windows)
                Add(SpawnKind.Window, window.Center, window.Center + window.Inward * 0.7f, window.Inward, window.Width, window.Height);

            // Углы комнаты — вершины контура пола.
            var center = room.Center;
            foreach (var corner in room.Outline)
            {
                var inward = center - corner;
                inward.y = 0f;
                if (inward.sqrMagnitude < 0.01f) continue;
                inward.Normalize();
                Add(SpawnKind.Corner, corner + inward * 0.25f, corner + inward * 0.8f, inward, 0.8f, 1.8f);
            }

            // Засады: с той стороны мебели, что дальше от центра комнаты.
            foreach (var item in room.Furniture)
            {
                var away = item.Center - center;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
                away.Normalize();
                float reach = Mathf.Max(item.Size.x, item.Size.z) * 0.5f;
                var side = Vector3.Cross(Vector3.up, away);
                var stand = item.Center + side * (reach + 0.45f);
                if (!room.Contains(stand, 0.2f)) stand = item.Center - side * (reach + 0.45f);
                if (!room.Contains(stand, 0.2f)) stand = item.Center - away * (reach + 0.45f);
                Add(SpawnKind.Furniture, item.Center, stand, (center - stand).normalized, item.Size.x, item.Size.y);
            }

            // Пол: разломы в свободных местах вокруг центра.
            Add(SpawnKind.Floor, center, center, Vector3.forward, 1.2f, 0.1f);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                var point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Mathf.Min(1.4f, room.MinDimension * 0.3f);
                if (room.Contains(point, 0.4f) && !room.InsideFurniture(point, 0.3f))
                    Add(SpawnKind.Floor, point, point, (center - point).normalized, 1f, 0.1f);
            }

            // Стена без проёмов: резервный портал-разлом для любых врагов.
            foreach (var wall in room.Walls)
            {
                if (wall.Width < 1f) continue;
                var origin = wall.Center;
                origin.y = floor + 1f;
                Add(SpawnKind.WallPortal, origin, origin + wall.Inward * 0.7f, wall.Inward, 1f, 2f);
            }

            void Add(SpawnKind kind, Vector3 origin, Vector3 stand, Vector3 facing, float width, float height)
            {
                stand.y = floor;
                facing.y = 0f;
                if (facing.sqrMagnitude < 0.001f) facing = Vector3.forward;
                if (kind != SpawnKind.Floor && room.InsideFurniture(stand, 0.15f)) return;
                Points.Add(new SpawnPoint { Kind = kind, Origin = origin, Stand = stand, Facing = facing.normalized, Width = width, Height = height });
            }
        }

        /// <summary>
        /// Выбирает точку: по предпочтениям противника, не ближе 1,5 м к игроку и по возможности
        /// вне его поля зрения; занятые точки пропускаются.
        /// </summary>
        public SpawnPoint Choose(SpawnKind[] preferences, Vector3 playerPosition, Vector3 playerForward, ICollection<SpawnPoint> taken, System.Random random)
        {
            var kinds = new List<SpawnKind>(preferences);
            if (!kinds.Contains(SpawnKind.WallPortal)) kinds.Add(SpawnKind.WallPortal);
            if (!kinds.Contains(SpawnKind.Floor)) kinds.Add(SpawnKind.Floor);
            playerForward.y = 0f;

            foreach (var kind in kinds)
            {
                SpawnPoint best = null;
                float bestScore = float.MinValue;
                foreach (var point in Points)
                {
                    if (point.Kind != kind || (taken != null && taken.Contains(point))) continue;
                    var offset = point.Stand - playerPosition;
                    offset.y = 0f;
                    float distance = offset.magnitude;
                    if (distance < MinDistanceToPlayer) continue;

                    float score = (float)random.NextDouble();
                    bool inView = playerForward.sqrMagnitude > 0.001f && Vector3.Dot(playerForward.normalized, offset / distance) > 0.5f;
                    if (!inView) score += 2f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = point;
                    }
                }
                if (best != null) return best;
            }

            // Комната слишком мала: берём самую дальнюю точку.
            SpawnPoint farthest = null;
            float farthestDistance = -1f;
            foreach (var point in Points)
            {
                float distance = Vector3.Distance(point.Stand, playerPosition);
                if (distance <= farthestDistance) continue;
                farthestDistance = distance;
                farthest = point;
            }
            return farthest;
        }

        public SpawnPoint FloorCenter
        {
            get
            {
                foreach (var point in Points)
                    if (point.Kind == SpawnKind.Floor) return point;
                return Points.Count > 0 ? Points[0] : null;
            }
        }
    }
}
