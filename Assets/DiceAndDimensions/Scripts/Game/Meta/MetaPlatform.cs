using System.Collections.Generic;
using System.Threading.Tasks;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif
using Meta.XR.EnvironmentDepth;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace DiceAndDimensions
{
    /// <summary>
    /// Входной слой для Meta Quest 3 на Meta XR Core SDK (GDD, разделы 2 и 9): OVRCameraRig, контроллеры,
    /// вибрация, passthrough и окклюзия по карте глубины. Игра запускается на ПК и выводится в Quest 3
    /// через Meta Quest Link (кабель или Air Link); тот же код работает и в автономной сборке под Android.
    /// Единственный файл вместе с MrukRoomSource, который знает о Meta SDK, — остальная игра работает
    /// через <see cref="IXrPlatform"/>.
    /// </summary>
    public sealed class MetaXrPlatform : MonoBehaviour, IXrPlatform
    {
        /// <summary>
        /// Поворот от позы контроллера OVR к позе хвата (ось рукояти). Если оружие в руке смотрит
        /// не туда, подправь это значение после проверки на гарнитуре.
        /// </summary>
        public static float GripPitch = -Hand.AimPitch;

        OVRCameraRig _rig;
        readonly float[] _vibrationUntil = new float[2];

        public string Name => Application.platform == RuntimePlatform.Android ? "Meta Quest (автономно)" : "Meta Quest через Link";

        /// <summary>
        /// Видит ли игрок свою комнату. Через Link passthrough работает, только если в приложении
        /// Meta Quest Link включено «Passthrough over Meta Quest Link»; пока он запускается — считаем, что да.
        /// </summary>
        public bool SeesRealRoom => OVRManager.IsInsightPassthroughInitialized() || OVRManager.IsInsightPassthroughInitPending();
        public Transform Head => _rig.centerEyeAnchor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Register()
        {
            PlatformRegistry.CreatePlatform = TryCreate;
            PlatformRegistry.CreateRoomSource = () => UseQuest ? (IRoomSource)new MrukRoomSource() : new SimulatedRoomSource();
        }

        // На устройстве XR может сообщить о гарнитуре позже первого кадра.
        static bool UseQuest => Application.platform == RuntimePlatform.Android || OVRManager.isHmdPresent;

        static IXrPlatform TryCreate()
        {
            var rig = FindAnyObjectByType<OVRCameraRig>();
            if (!UseQuest)
            {
                // Гарнитура не подключена через Link: отдаём управление мыши и клавиатуре, риг не трогает камеру.
                if (rig != null) rig.enabled = false;
                return null;
            }

            if (rig == null)
            {
                var go = new GameObject("OVRCameraRig");
                rig = go.AddComponent<OVRCameraRig>();
                go.AddComponent<OVRManager>();
            }

            var platform = rig.gameObject.AddComponent<MetaXrPlatform>();
            platform._rig = rig;
            rig.UpdatedAnchors += platform.SyncControllers;
            platform.SetupMixedReality();
            return platform;
        }

        void SetupMixedReality()
        {
            // Passthrough: игрок видит свою комнату, виртуальные объекты встраиваются в неё.
            var manager = OVRManager.instance;
            if (manager != null) manager.isInsightPassthroughEnabled = true;

            var layer = FindAnyObjectByType<OVRPassthroughLayer>();
            if (layer == null) layer = _rig.gameObject.AddComponent<OVRPassthroughLayer>();

            foreach (var camera in _rig.GetComponentsInChildren<Camera>())
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                camera.nearClipPlane = 0.05f;
            }

            // Окклюзия по карте глубины: враг за настоящим столом частично закрыт столом.
            if (EnvironmentDepthManager.IsSupported)
            {
                var depth = FindAnyObjectByType<EnvironmentDepthManager>();
                if (depth == null) depth = _rig.gameObject.AddComponent<EnvironmentDepthManager>();
                depth.OcclusionShadersMode = OcclusionShadersMode.SoftOcclusion;
                depth.enabled = true;
            }
        }

        void OnDestroy()
        {
            if (_rig != null) _rig.UpdatedAnchors -= SyncControllers;
        }

        // Повторно применяем только позу, не генерируя нажатий и ударов.
        void SyncControllers(OVRCameraRig rig)
        {
            if (Game.Rig == null || !ReferenceEquals(Game.Platform, this)) return;
            Sync(Game.Rig.Left, OVRInput.Controller.LTouch);
            Sync(Game.Rig.Right, OVRInput.Controller.RTouch);
        }

        void Sync(Hand hand, OVRInput.Controller controller)
        {
            if (hand == null || !hand.Tracked || !Tracked(controller)) return;
            var pose = GripPose(controller);
            hand.transform.SetPositionAndRotation(pose.position, pose.rotation);
            if (hand.Held != null) hand.Held.RefreshGrip();
        }

        static bool Tracked(OVRInput.Controller controller) =>
            OVRInput.IsControllerConnected(controller) && OVRInput.GetControllerPositionTracked(controller)
            && OVRInput.GetControllerOrientationTracked(controller);

        Pose GripPose(OVRInput.Controller controller)
        {
            var space = _rig.trackingSpace;
            return new Pose(space.TransformPoint(OVRInput.GetLocalControllerPosition(controller)),
                space.rotation * OVRInput.GetLocalControllerRotation(controller) * Quaternion.Euler(GripPitch, 0f, 0f));
        }

        public HandState GetHand(HandSide side)
        {
            var controller = side == HandSide.Left ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;
            var pose = GripPose(controller);
            return new HandState
            {
                Tracked = Tracked(controller),
                Position = pose.position,
                Rotation = pose.rotation,
                Grip = OVRInput.Get(OVRInput.Axis1D.PrimaryHandTrigger, controller),
                Trigger = OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger, controller),
                Stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, controller),
                PrimaryButton = OVRInput.Get(OVRInput.Button.One, controller),
                SecondaryButton = OVRInput.Get(OVRInput.Button.Two, controller)
            };
        }

        public void Vibrate(HandSide side, float amplitude, float seconds)
        {
            var controller = side == HandSide.Left ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;
            OVRInput.SetControllerVibration(1f, Mathf.Clamp01(amplitude), controller);
            _vibrationUntil[(int)side] = Time.unscaledTime + seconds;
        }

        void Update()
        {
            for (int i = 0; i < 2; i++)
            {
                if (_vibrationUntil[i] <= 0f || Time.unscaledTime < _vibrationUntil[i]) continue;
                _vibrationUntil[i] = 0f;
                OVRInput.SetControllerVibration(0f, 0f, i == 0 ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch);
            }
        }
    }

    /// <summary>
    /// Слой комнаты на Mixed Reality Utility Kit (GDD, раздел 5): загружает размеченную модель комнаты
    /// из системной настройки пространства Quest 3 и переводит её в <see cref="RoomModel"/>.
    /// Через Link данные комнаты приходят с гарнитуры, если в приложении Link включено «Spatial Data over Meta Quest Link».
    /// </summary>
    public sealed class MrukRoomSource : IRoomSource
    {
        const MRUKAnchor.SceneLabels FurnitureLabels =
            MRUKAnchor.SceneLabels.TABLE | MRUKAnchor.SceneLabels.COUCH | MRUKAnchor.SceneLabels.BED |
            MRUKAnchor.SceneLabels.STORAGE | MRUKAnchor.SceneLabels.OTHER | MRUKAnchor.SceneLabels.SCREEN |
            MRUKAnchor.SceneLabels.PLANT | MRUKAnchor.SceneLabels.LAMP;

        public RoomScanState State { get; private set; } = RoomScanState.Loading;
        public RoomModel Model { get; private set; }

        static MRUK EnsureMruk()
        {
            if (MRUK.Instance != null) return MRUK.Instance;

            // Создаём выключенным, чтобы задать настройки до Awake: сцену грузим сами, а не при запуске.
            var go = new GameObject("MRUK");
            go.SetActive(false);
            var mruk = go.AddComponent<MRUK>();
            mruk.SceneSettings = new MRUK.MRUKSettings
            {
                DataSource = MRUK.SceneDataSource.Device,
                LoadSceneOnStartup = false
            };
            mruk.EnableWorldLock = true;
            go.SetActive(true);
            return mruk;
        }

        public async void Load()
        {
            State = RoomScanState.Loading;
            Model = null;
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                const string permission = OVRPermissionsRequester.ScenePermission;
                if (!Permission.HasUserAuthorizedPermission(permission))
                {
                    State = RoomScanState.WaitingPermission;
                    bool denied = false;
                    var callbacks = new PermissionCallbacks();
                    callbacks.PermissionDenied += _ => denied = true;
                    Permission.RequestUserPermission(permission, callbacks);
                    // Если диалог открыт системой, обратный вызов может не прийти.
                    float deadline = Time.realtimeSinceStartup + 60f;
                    while (!denied && !Permission.HasUserAuthorizedPermission(permission)
                           && Time.realtimeSinceStartup < deadline)
                        await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                    if (!Permission.HasUserAuthorizedPermission(permission))
                    {
                        State = RoomScanState.NoPermission;
                        return;
                    }
                    State = RoomScanState.Loading;
                }
#endif
                var mruk = EnsureMruk();
                await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                var result = await mruk.LoadSceneFromDevice(false);
                switch (result)
                {
                    case MRUK.LoadDeviceResult.Success:
                        // Локализация комнаты может завершиться позже загрузки якорей.
                        float until = Time.realtimeSinceStartup + 5f;
                        do
                        {
                            var room = mruk.GetCurrentRoom();
                            if (room == null)
                                room = mruk.Rooms.Find(r => r != null && r.IsPositionInRoom(Game.Platform.Head.position, false));
                            if (room != null && room.FloorAnchors.Count > 0 && room.GetRoomOutline()?.Count >= 3)
                            {
                                Model = Convert(room);
                                break;
                            }
                            await Awaitable.NextFrameAsync(Application.exitCancellationToken);
                        } while (Time.realtimeSinceStartup < until);
                        if (Model == null)
                        {
                            State = RoomScanState.NotLocated;
                            break;
                        }
                        State = RoomScanState.Ready;
                        break;
                    case MRUK.LoadDeviceResult.NoScenePermission:
                        State = RoomScanState.NoPermission;
                        break;
                    case MRUK.LoadDeviceResult.NoRoomsFound:
                        State = RoomScanState.NotScanned;
                        break;
                    default:
                        State = RoomScanState.Failed;
                        break;
                }
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                State = RoomScanState.Failed;
            }
        }

        /// <summary>Открывает системную настройку пространства Quest 3.</summary>
        public async Task RequestSpaceSetupAsync()
        {
            try
            {
                await OVRScene.RequestSpaceSetup();
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        static RoomModel Convert(MRUKRoom room)
        {
            var model = new RoomModel();
            if (room.FloorAnchors.Count > 0) model.FloorY = room.FloorAnchors[0].transform.position.y;
            model.CeilingY = room.CeilingAnchors.Count > 0 ? room.CeilingAnchors[0].transform.position.y : model.FloorY + 2.5f;

            foreach (var point in room.GetRoomOutline())
                model.Outline.Add(new Vector3(point.x, model.FloorY, point.z));

            var center = model.Center;
            foreach (var anchor in room.Anchors)
            {
                if (anchor == null) continue;
                var transform = anchor.transform;

                if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.WALL_FACE) && anchor.PlaneRect.HasValue)
                {
                    model.Walls.Add(new RoomWall
                    {
                        Center = transform.position, Inward = Inward(transform, center),
                        Width = anchor.PlaneRect.Value.width, Height = anchor.PlaneRect.Value.height
                    });
                }
                else if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME | MRUKAnchor.SceneLabels.WINDOW_FRAME) && anchor.PlaneRect.HasValue)
                {
                    var opening = new RoomOpening
                    {
                        Center = transform.position, Inward = Inward(transform, center),
                        Width = anchor.PlaneRect.Value.width, Height = anchor.PlaneRect.Value.height
                    };
                    if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME)) model.Doors.Add(opening);
                    else model.Windows.Add(opening);
                }
                else if (anchor.HasAnyLabel(FurnitureLabels) && anchor.VolumeBounds.HasValue)
                {
                    // У объёмов MRUK локальная ось Z направлена вверх, X и Y лежат в горизонтальной плоскости.
                    var bounds = anchor.VolumeBounds.Value;
                    var forward = Vector3.ProjectOnPlane(transform.up, Vector3.up);
                    if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
                    model.Furniture.Add(new RoomFurniture
                    {
                        Kind = KindOf(anchor),
                        Center = transform.TransformPoint(bounds.center),
                        Rotation = Quaternion.LookRotation(forward.normalized, Vector3.up),
                        Size = new Vector3(bounds.size.x, bounds.size.z, bounds.size.y)
                    });
                }
            }
            return model;
        }

        /// <summary>Нормаль плоскости, развёрнутая внутрь комнаты.</summary>
        static Vector3 Inward(Transform plane, Vector3 roomCenter)
        {
            var normal = Vector3.ProjectOnPlane(plane.forward, Vector3.up);
            if (normal.sqrMagnitude < 0.001f) normal = Vector3.forward;
            normal.Normalize();
            var toCenter = roomCenter - plane.position;
            toCenter.y = 0f;
            return Vector3.Dot(normal, toCenter) < 0f ? -normal : normal;
        }

        static FurnitureKind KindOf(MRUKAnchor anchor)
        {
            if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE)) return FurnitureKind.Table;
            if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.COUCH)) return FurnitureKind.Couch;
            if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.BED)) return FurnitureKind.Bed;
            if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.STORAGE)) return FurnitureKind.Storage;
            return FurnitureKind.Other;
        }
    }
}
