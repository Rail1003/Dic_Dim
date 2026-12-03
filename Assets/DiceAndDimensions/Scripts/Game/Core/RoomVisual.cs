using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Модель комнаты, нарисованная виртуально: пол, контуры стен, дверные и оконные проёмы, мебель.
    /// Нужна, когда игрок не видит настоящую комнату — без гарнитуры (мышь и клавиатура) или когда
    /// passthrough через Quest Link выключен. Если passthrough работает, модель скрыта: игрок видит
    /// свою настоящую комнату, а враги выходят из её настоящих дверей и углов.
    /// </summary>
    public sealed class RoomVisual : MonoBehaviour
    {
        GameObject _content;

        public static void HideCurrent()
        {
            var existing = FindAnyObjectByType<RoomVisual>();
            if (existing != null) Destroy(existing.gameObject);
        }

        public static RoomVisual Show(RoomModel room)
        {
            HideCurrent();
            var visual = new GameObject("DD Room Visual").AddComponent<RoomVisual>();
            visual.Build(room);
            return visual;
        }

        void Build(RoomModel room)
        {
            _content = Prim.Empty("Content", transform);
            var root = _content.transform;
            float floor = room.FloorY;
            float height = Mathf.Max(2f, room.CeilingY - floor);

            // Пол: тёмный камень по границам комнаты.
            if (room.Outline.Count >= 3)
            {
                var bounds = new Bounds(room.Outline[0], Vector3.zero);
                foreach (var point in room.Outline) bounds.Encapsulate(point);
                var floorQuad = Prim.Quad("Floor", root, new Vector3(bounds.center.x, floor - 0.002f, bounds.center.z),
                    new Vector2(bounds.size.x, bounds.size.z), Mat.Opaque(new Color(0.16f, 0.15f, 0.14f)));
                floorQuad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                // Контур стен: низкий плинтус и полупрозрачные стены, чтобы видеть границы игровой зоны.
                var wallMaterial = Mat.Transparent(new Color(0.35f, 0.3f, 0.28f, 0.35f));
                var trimMaterial = Mat.Opaque(new Color(0.3f, 0.26f, 0.22f));
                for (int i = 0; i < room.Outline.Count; i++)
                {
                    var a = room.Outline[i];
                    var b = room.Outline[(i + 1) % room.Outline.Count];
                    var mid = (a + b) * 0.5f;
                    float length = Vector3.Distance(a, b);
                    if (length < 0.05f) continue;
                    var rotation = Quaternion.LookRotation(Vector3.Cross(Vector3.up, (b - a).normalized), Vector3.up);

                    var wall = Prim.Quad("Wall", root, new Vector3(mid.x, floor + height * 0.5f, mid.z), new Vector2(length, height), wallMaterial);
                    wall.transform.rotation = rotation;
                    var trim = Prim.Box("Trim", root, new Vector3(mid.x, floor + 0.05f, mid.z), new Vector3(length, 0.1f, 0.04f), trimMaterial);
                    trim.transform.rotation = rotation;
                }
            }

            // Двери и окна — тёмные проёмы: именно отсюда выходят противники.
            foreach (var door in room.Doors) Opening(root, door, new Color(0.05f, 0.04f, 0.04f), "Door");
            foreach (var window in room.Windows) Opening(root, window, new Color(0.35f, 0.5f, 0.6f), "Window");

            // Мебель — простые объёмы, за которыми прячутся враги.
            var furnitureMaterial = Mat.Opaque(new Color(0.38f, 0.27f, 0.18f));
            foreach (var item in room.Furniture)
            {
                var box = Prim.Box(item.Kind.ToString(), root, item.Center, item.Size, furnitureMaterial);
                box.transform.rotation = item.Rotation;
            }
        }

        static void Opening(Transform root, RoomOpening opening, Color color, string name)
        {
            var quad = Prim.Quad(name, root, opening.Center + opening.Inward * 0.01f, new Vector2(opening.Width, opening.Height), Mat.Opaque(color));
            quad.transform.rotation = Quaternion.LookRotation(-opening.Inward, Vector3.up);
        }

        void Update()
        {
            bool show = Game.Platform == null || !Game.Platform.SeesRealRoom;
            if (_content.activeSelf != show) _content.SetActive(show);
        }
    }
}
