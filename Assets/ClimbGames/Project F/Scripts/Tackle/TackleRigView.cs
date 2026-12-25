using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 설치 화면의 채비: 물리 없이 로드 끝에서 곧게 내린 줄 위에 장비를 놓음
    // - 로드 · 릴만 FishingRig 에 닮 (릴이 릴시트를 따라감). 줄이 없어 채비 물리는 만들어지지 않음
    // - 줄에 다는 장비는 채비에 달지 않은 프리팹을 TackleLayout 자리에 놓음. 장비 크기는 실제 그대로, 줄 길이는 늘 같음
    // - 자리는 모델 가운데 (채비의 거리와 같은 기준). 바늘만 줄이 묶이는 점
    // - 줄은 릴 → 가이드 → 로드 끝 → 바늘을 직접 이어 그림
    [DefaultExecutionOrder(100)]
    public class TackleRigView : MonoBehaviour
    {
        // 놓인 장비 하나 (찌는 연결구와 한 짝)
        public class Piece
        {
            public RigItem item;
            public FishingLineItem equipment;
            public FishingConnector connector;  // 찌가 아니면 null
            public Size size;
            public float position;              // 바늘에서 모델 가운데까지의 화면 자리 (m)
        }

        // 장비 모델이 줄에서 차지하는 길이 (m)
        public struct Size
        {
            public float center;    // 물리점에서 자리(모델 가운데)까지. 로드 쪽 +
            public float below;     // 자리에서 바늘 쪽 · 로드 쪽 모델 끝까지
            public float above;
        }

        private const float FloatTilt = -80f;   // 몸통에 줄이 지나지 않는 찌를 로드 반대쪽(화면 오른쪽)으로 눕히는 각 (deg): 맨 위에 달아도 로드와 겹치지 않음

        [SerializeField] private FishingRig rig;
        [Tooltip("로드를 붙일 곳. +Z 가 로드 끝 쪽")]
        [SerializeField] private Transform rodPivot;
        [SerializeField] private Material lineMaterial;
        [Tooltip("화면 줄 최소 굵기 (픽셀)")]
        [SerializeField, Range(0.5f, 5f)] private float minPixelWidth = 2f;

        private readonly List<Piece> pieces = new List<Piece>();        // 바늘부터 로드 쪽
        private readonly List<Piece> spares = new List<Piece>();        // 다시 놓을 때 쓰는 남은 모델
        private readonly List<LineRenderer> strands = new List<LineRenderer>();
        private readonly List<Vector3> points = new List<Vector3>();
        private readonly TackleLayout layout = new TackleLayout(RigSetup.MaxItemDistance, RigSetup.MaxStopperDistance);
        private readonly TackleLayout dragLayout = new TackleLayout(RigSetup.MaxItemDistance, RigSetup.MaxStopperDistance);     // 끄는 장비를 뺀 배치: 놓일 자리는 늘 이것으로 계산 (미리 보기에 흔들리지 않게)
        private readonly Dictionary<(RigItemKind, int), Size> sizes = new Dictionary<(RigItemKind, int), Size>();
        private Dictionary<int, float> lastPositions = new Dictionary<int, float>();        // 장비(놓은 순서 번호)마다 지난번에 그린 자리 (m)
        private Dictionary<int, float> dragPositions = new Dictionary<int, float>();        // 끌기 시작할 때의 lastPositions
        private List<RigItem> dragItems = new List<RigItem>();              // dragLayout 에 놓인 장비
        private Camera viewCamera;
        private FishingGear gear;
        private LineData line;
        private LineData leader;        // 목줄을 쓰지 않으면 null
        private bool isShown;

        public FishingRig Rig => rig;
        public Transform RodPivot => rodPivot;
        public IReadOnlyList<Piece> Pieces => pieces;
        public float Length => TackleLayout.Length;
        // 줄이 로드에서 나오는 점 (끝 가이드 링)
        public Vector3 TipPosition => rig.Rod != null ? rig.Rod.LineTip.position : rodPivot.position;
        public Vector3 HookPosition => TipPosition + Vector3.down * TackleLayout.Length;
        public Vector3 ReelPosition => rig.Rod != null && rig.Rod.ReelSeat != null ? rig.Rod.ReelSeat.position : rodPivot.position;

        void LateUpdate()
        {
            if (isShown)
                DrawLine();
        }

        public void SetCamera(Camera value)
        {
            viewCamera = value;
        }

        // 로드 · 릴을 고른 것으로 바꿔 닮
        public void SetGear(FishingGear value)
        {
            if (rig.Rod == null || gear == null || gear.Rod.id != value.Rod.id || gear.Reel.id != value.Reel.id)
            {
                FishingEquipmentFactory.RemoveAll(rig);
                var rod = FishingEquipmentFactory.Create<FishingRod, RodData>(value.Rod, rodPivot);
                if (rod != null)
                {
                    rod.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    rig.Attach(rod);
                }
                var reel = FishingEquipmentFactory.Create<FishingReel, ReelData>(value.Reel, rig.transform);
                if (reel != null)
                    rig.Attach(reel);
            }
            gear = value;
            line = value.Line.data;
        }

        // 채비 조합을 곧은 줄 위에 놓음
        public void Show(RigSetup setup)
        {
            isShown = true;
            leader = setup.useLeader && setup.Find(RigItemKind.Swivel) != null ? new FishingLineSpec(setup.leaderLineId).data : null;

            spares.AddRange(pieces);
            pieces.Clear();
            layout.Clear();
            List<RigItem> items = setup.GetPieces();
            for (int i = 0; i < items.Count; i++)
            {
                Piece piece = Take(items[i]);
                if (piece == null)
                    continue;

                piece.item = items[i];
                AddTo(layout, items[i], piece.size);
                pieces.Add(piece);
            }
            for (int i = 0; i < spares.Count; i++)
                DestroyPiece(spares[i]);
            spares.Clear();

            Vector3 hook = HookPosition;
            lastPositions.Clear();
            for (int i = 0; i < pieces.Count; i++)
            {
                pieces[i].position = layout.GetPosition(i);
                lastPositions[pieces[i].item.placedOrder] = pieces[i].position;
                Place(pieces[i], hook + Vector3.up * (pieces[i].position - pieces[i].size.center));
            }
        }

        // 설치 화면을 비움 (시뮬레이션을 켤 때). 로드 · 릴도 없앰
        public void Clear()
        {
            isShown = false;
            for (int i = 0; i < pieces.Count; i++)
                DestroyPiece(pieces[i]);
            pieces.Clear();
            layout.Clear();
            ForgetPositions();
            for (int i = 0; i < strands.Count; i++)
                strands[i].enabled = false;
            FishingEquipmentFactory.RemoveAll(rig);
            gear = null;
        }

        // 지난번에 그린 자리를 잊음: 다음 Show 는 처음부터 새로 놓음
        public void ForgetPositions()
        {
            lastPositions.Clear();
        }

        // 끌기 시작할 때 그린 자리로 되돌림 (취소)
        public void RestorePositions()
        {
            lastPositions = new Dictionary<int, float>(dragPositions);
        }

        public Vector3 GetCenter(Piece piece)
        {
            return HookPosition + Vector3.up * (piece.position + (piece.size.above - piece.size.below) * 0.5f);
        }

        // 끌기의 기준 배치를 정함. items 끄는 장비를 뺀 장비 (바늘부터 로드 쪽)
        public void SetDragBase(List<RigItem> items)
        {
            dragItems = items;
            dragPositions = new Dictionary<int, float>(lastPositions);
            dragLayout.Clear();
            for (int i = 0; i < dragItems.Count; i++)
                AddTo(dragLayout, dragItems[i], GetSize(dragItems[i]));
        }

        // 화면 점에 해당하는 줄 위 자리 (m, 바늘에서). offset 줄에서 옆으로 떨어진 화면 거리 (픽셀, 부호는 쪽)
        public float GetDragPosition(Vector2 screenPoint, out float offset)
        {
            Vector2 bottom = viewCamera.WorldToScreenPoint(HookPosition);
            Vector2 top = viewCamera.WorldToScreenPoint(TipPosition);
            Vector2 axis = top - bottom;
            float size = axis.magnitude;
            if (size < 1f)
            {
                offset = float.PositiveInfinity;
                return 0f;
            }

            axis /= size;
            Vector2 local = screenPoint - bottom;
            offset = local.x * axis.y - local.y * axis.x;
            return Vector2.Dot(local, axis) / size * TackleLayout.Length;
        }

        // 줄 위 자리에 놓을 때 바늘에서의 실제 거리 (m)
        public float GetDragDistance(float position)
        {
            return dragLayout.ToDistance(position);
        }

        // 바늘에서의 실제 거리(m)에 해당하는 줄 위 점 (줄 옆 눈금)
        public Vector3 GetLinePoint(float distance)
        {
            return HookPosition + Vector3.up * layout.ToPosition(distance);
        }

        // 기준 배치의 그 자리에 놓인 kind 장비 (없으면 null). margin 모델 밖으로 더 봐 주는 길이 (m)
        public RigItem FindDragBase(float position, RigItemKind kind, float margin)
        {
            for (int i = 0; i < dragItems.Count; i++)
            {
                if (dragItems[i].kind != kind)
                    continue;

                Size size = GetSize(dragItems[i]);
                float offset = position - dragLayout.GetPosition(i);
                if (offset >= -size.below - margin && offset <= size.above + margin)
                    return dragItems[i];
            }
            return null;
        }

        // 달린 장비를 끌 때 시작 자리 (m, 바늘에서): 겹치지 않게 비켜 그린 자리가 아니라 실제 거리의 자리 (잡는 순간 거리가 튀지 않게)
        // 최대 설치 거리를 넘는 찌멈춤은 맨 위보다 위
        public float GetDragStart(RigItem item)
        {
            return dragLayout.ToDragPosition(item.distance);
        }

        // 화면 점에서 radius(픽셀) 안의 가장 가까운 장비 (모델이 놓인 줄 구간까지의 화면 거리)
        public Piece Pick(Vector2 screenPoint, float radius)
        {
            Piece nearest = null;
            float best = radius;
            Vector3 hook = HookPosition;
            for (int i = 0; i < pieces.Count; i++)
            {
                Piece piece = pieces[i];
                Vector2 bottom = viewCamera.WorldToScreenPoint(hook + Vector3.up * (piece.position - piece.size.below));
                Vector2 top = viewCamera.WorldToScreenPoint(hook + Vector3.up * (piece.position + piece.size.above));
                Vector2 span = top - bottom;
                float ratio = span.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(screenPoint - bottom, span) / span.sqrMagnitude) : 0f;
                float distance = Vector2.Distance(screenPoint, bottom + span * ratio);
                if (piece.connector != null && piece.equipment is FishingBobber)
                    distance = Mathf.Min(distance, Vector2.Distance(screenPoint, viewCamera.WorldToScreenPoint(GetBounds(piece.equipment).center)));
                if (distance < best)
                {
                    best = distance;
                    nearest = piece;
                }
            }
            return nearest;
        }

        // 같은 종류 · 스펙의 남은 모델이 있으면 다시 쓰고, 없으면 만듦
        Piece Take(RigItem item)
        {
            for (int i = 0; i < spares.Count; i++)
            {
                if (spares[i].item.kind == item.kind && spares[i].item.specId == item.specId)
                {
                    Piece spare = spares[i];
                    spares.RemoveAt(i);
                    return spare;
                }
            }

            Piece piece = Create(item);
            if (piece == null)
                return null;

            if (sizes.TryGetValue((item.kind, item.specId), out piece.size) == false)
            {
                piece.size = Measure(piece);
                sizes.Add((item.kind, item.specId), piece.size);
            }
            return piece;
        }

        // 장비 크기 (처음 보는 장비면 모델을 만들어 한 번 잼)
        Size GetSize(RigItem item)
        {
            if (sizes.TryGetValue((item.kind, item.specId), out Size size))
                return size;

            Piece piece = Create(item);
            if (piece != null)
            {
                size = Measure(piece);
                DestroyPiece(piece);
            }
            sizes.Add((item.kind, item.specId), size);
            return size;
        }

        // 막 만든 모델로 잼
        static Size Measure(Piece piece)
        {
            // 몸통에 줄이 지나지 않는 찌는 옆으로 비켜 있으므로 연결구만큼만 자리를 차지함
            FishingLineItem model = piece.connector != null ? piece.connector.GetLineModel(piece.equipment as FishingBobber) : piece.equipment;
            model.GetLineExtent(out float bottom, out float top);
            float center = piece.item.kind == RigItemKind.Hook ? 0f : (bottom + top) * 0.5f;
            return new Size { center = center, below = Mathf.Max(0f, center - bottom), above = Mathf.Max(0f, top - center) };
        }

        void AddTo(TackleLayout target, RigItem item, Size size)
        {
            float last = lastPositions.TryGetValue(item.placedOrder, out float position) ? position : float.NaN;
            target.Add(item.distance, size.below, size.above, item.placedOrder, last);
        }

        Piece Create(RigItem item)
        {
            var piece = new Piece { item = item };
            switch (item.kind)
            {
                case RigItemKind.Bobber:
                    var spec = new FishingBobberSpec(item.specId);
                    var connector = FishingEquipmentFactory.Create<FishingConnector, ConnectorData>(new FishingConnectorSpec(spec.connectorId), transform);
                    var bobber = FishingEquipmentFactory.Create<FishingBobber, BobberData>(spec, transform);
                    if (bobber != null && connector != null)
                        bobber.SetConnector(connector);
                    piece.connector = connector;
                    piece.equipment = bobber;
                    break;
                case RigItemKind.Stopper:
                    piece.equipment = FishingEquipmentFactory.Create<FishingStopper, RigItemData>(new FishingItemSpec(item.kind, item.specId), transform);
                    break;
                default:
                    piece.equipment = FishingEquipmentFactory.Create<FishingItem, RigItemData>(new FishingItemSpec(item.kind, item.specId), transform);
                    break;
            }

            if (piece.equipment != null)
                return piece;

            DestroyPiece(piece);
            return null;
        }

        static void Place(Piece piece, Vector3 position)
        {
            Vector3 axis = IsLinePassing(piece) ? Vector3.up : Quaternion.AngleAxis(FloatTilt, Vector3.forward) * Vector3.up;
            if (piece.connector != null)
            {
                piece.connector.Snap();
                piece.connector.Follow(position, Vector3.up, Vector3.down, axis, 1f);
            }
            piece.equipment.Snap();
            piece.equipment.Follow(position, Vector3.up, Vector3.down, axis, 1f);
        }

        // 줄이 찌 몸통을 지나는 구멍찌
        static bool IsLinePassing(Piece piece)
        {
            return piece.connector != null && piece.connector.Data.IsLinePassing;
        }

        static Bounds GetBounds(Component target)
        {
            var bounds = new Bounds(target.transform.position, Vector3.zero);
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
                bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        static void DestroyPiece(Piece piece)
        {
            if (piece.equipment != null)
                Destroy(piece.equipment.gameObject);
            if (piece.connector != null)
                Destroy(piece.connector.gameObject);
        }

        // 릴에서 바늘까지. 도래에서 끊어 위 · 아래 고리에 각각 묶고, 가장 아래 도래 밑은 목줄
        void DrawLine()
        {
            if (rig.Rod == null || line == null)
                return;

            int strand = 0;
            points.Clear();
            if (rig.Reel != null)
            {
                rig.Reel.FollowSeat();
                if (rig.Reel.LineExit != null)
                    points.Add(rig.Reel.LineExit.position);
            }
            foreach (Transform guide in rig.Rod.LineGuides)
            {
                if (guide != null && guide != rig.Rod.LineTip)
                    points.Add(guide.position);
            }
            points.Add(TipPosition);

            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                FishingLineItem item = pieces[i].equipment;
                if (item.SplitsLine == false)
                    continue;

                points.Add(item.UpperTie.position);
                DrawStrand(strand++, line);
                points.Add(item.LowerTie.position);
            }
            points.Add(HookPosition);
            DrawStrand(strand++, leader ?? line);

            for (int i = strand; i < strands.Count; i++)
                strands[i].enabled = false;
        }

        void DrawStrand(int index, LineData data)
        {
            if (index == strands.Count)
            {
                var strandObject = new GameObject($"LineStrand{index}");
                strandObject.transform.SetParent(transform, false);
                var created = strandObject.AddComponent<LineRenderer>();
                created.sharedMaterial = lineMaterial;
                created.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                created.numCornerVertices = 2;
                strands.Add(created);
            }

            LineRenderer renderer = strands[index];
            renderer.enabled = true;
            renderer.positionCount = points.Count;
            for (int i = 0; i < points.Count; i++)
                renderer.SetPosition(i, points[i]);
            renderer.startColor = renderer.endColor = data.color;
            renderer.widthMultiplier = Mathf.Max(data.Diameter, GetPixelSize(points[points.Count - 1]) * minPixelWidth);
            points.Clear();
        }

        // 그 자리에서 화면 1픽셀의 크기 (m)
        float GetPixelSize(Vector3 position)
        {
            if (viewCamera == null || viewCamera.pixelHeight <= 0)
                return 0f;

            float depth = Vector3.Dot(position - viewCamera.transform.position, viewCamera.transform.forward);
            return 2f * Mathf.Max(0f, depth) * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) / viewCamera.pixelHeight;
        }
    }
}
