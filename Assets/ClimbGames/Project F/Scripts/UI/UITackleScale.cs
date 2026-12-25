using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ClimbGames.ProjectF
{
    // 채비 설치 화면의 줄 옆 눈금: 바늘에서의 거리를 10cm · 50cm · 1m 선과 숫자로 표시 (줄 오른쪽, 이름표는 왼쪽)
    // - 자리는 UIPanelTackle 이 매 프레임 줄 위 점을 넣어 줌 (화면 이동 · 회전 · 확대를 따라감)
    // - 간격이 좁아지면 짧은 선부터 숨김
    [RequireComponent(typeof(CanvasRenderer))]
    public class UITackleScale : MaskableGraphic
    {
        private const int StepsPerMeter = 10;       // 1m 를 나누는 수 (10cm)
        private const float LineGap = 10f;          // 줄과 눈금 사이
        private const float TextGap = 8f;           // 긴 선과 숫자 사이
        private const float MinSpacing = 8f;        // 선 사이가 이보다 좁으면 숨김

        [SerializeField] private TMP_Text txt_number;       // 숫자 원본
        [Tooltip("선 길이: 10cm, 50cm, 1m")]
        [SerializeField] private Vector3 lengths = new Vector3(8f, 14f, 22f);
        [SerializeField, Range(0.5f, 5f)] private float thickness = 2f;

        private readonly List<Vector2> points = new List<Vector2>();    // 0m 부터 10cm 마다 줄 위 자리 (이 사각형 기준)
        private readonly List<TMP_Text> numbers = new List<TMP_Text>();

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
            if (txt_number != null)
                txt_number.gameObject.SetActive(false);
        }

        // view 의 줄에 맞춰 maxDistance(m, 1m 단위)까지 그림
        public void Show(TackleRigView view, Camera viewCamera, Camera canvasCamera, float maxDistance)
        {
            int count = Mathf.RoundToInt(Mathf.Max(0f, maxDistance) * StepsPerMeter) + 1;
            bool isChanged = points.Count != count;
            while (points.Count > count)
                points.RemoveAt(points.Count - 1);
            for (int i = 0; i < count; i++)
            {
                Vector3 screen = viewCamera.WorldToScreenPoint(view.GetLinePoint((float)i / StepsPerMeter));
                if (screen.z <= 0f || RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, canvasCamera, out Vector2 local) == false)
                {
                    Hide();
                    return;
                }

                if (i == points.Count)
                    points.Add(local);
                isChanged |= (points[i] - local).sqrMagnitude > 1e-4f;
                points[i] = local;
            }

            if (isChanged == false)
                return;

            SetVerticesDirty();
            UpdateNumbers();
        }

        public void Hide()
        {
            if (points.Count == 0)
                return;

            points.Clear();
            SetVerticesDirty();
            UpdateNumbers();
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            if (points.Count < 2)
                return;

            Vector2 side = GetSide(out float spacing);
            Vector2 along = new Vector2(-side.y, side.x) * (thickness * 0.5f);
            for (int i = 0; i < points.Count; i++)
            {
                bool isMeter = i % StepsPerMeter == 0;
                bool isHalf = isMeter == false && i % (StepsPerMeter / 2) == 0;
                if (spacing * (isMeter ? StepsPerMeter : isHalf ? StepsPerMeter / 2 : 1) < MinSpacing)
                    continue;

                Vector2 start = points[i] + side * LineGap;
                Vector2 end = start + side * (isMeter ? lengths.z : isHalf ? lengths.y : lengths.x);
                int index = vertices.currentVertCount;
                vertices.AddVert(start - along, color, Vector2.zero);
                vertices.AddVert(start + along, color, Vector2.zero);
                vertices.AddVert(end + along, color, Vector2.zero);
                vertices.AddVert(end - along, color, Vector2.zero);
                vertices.AddTriangle(index, index + 1, index + 2);
                vertices.AddTriangle(index, index + 2, index + 3);
            }
        }

        // 1m 마다 숫자 (바늘 자리 0 은 뺌)
        void UpdateNumbers()
        {
            Vector2 side = GetSide(out float spacing);
            int count = spacing * StepsPerMeter >= MinSpacing * 3f ? (points.Count - 1) / StepsPerMeter : 0;
            while (txt_number != null && numbers.Count < count)
            {
                TMP_Text created = Instantiate(txt_number, transform);
                created.text = $"{numbers.Count + 1}m";
                numbers.Add(created);
            }
            for (int i = 0; i < numbers.Count; i++)
            {
                numbers[i].gameObject.SetActive(i < count);
                if (i < count)
                    numbers[i].rectTransform.localPosition = points[(i + 1) * StepsPerMeter] + side * (LineGap + lengths.z + TextGap);
            }
        }

        // 줄에서 눈금을 그리는 쪽 (화면 오른쪽). spacing 10cm 간격
        Vector2 GetSide(out float spacing)
        {
            spacing = 0f;
            if (points.Count < 2)
                return Vector2.right;

            Vector2 line = points[points.Count - 1] - points[0];
            spacing = line.magnitude / (points.Count - 1);
            if (spacing < 1e-3f)
                return Vector2.right;

            line.Normalize();
            var side = new Vector2(line.y, -line.x);
            return side.x < 0f ? -side : side;
        }
    }
}
