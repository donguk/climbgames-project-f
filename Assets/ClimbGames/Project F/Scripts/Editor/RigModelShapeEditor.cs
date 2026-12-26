#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // RigModelShape 편집: 인스펙터 슬라이더, 씬 핸들, 모델 렌더러 경계로 맞추기
    // - 값은 SerializedProperty 로 바꿈 (되돌리기 · 프리팹 오버라이드가 그대로 동작)
    // - 씬 핸들: 머리 · 몸통 아래 · 몸통 위 · 무게중심은 축을 따라, 지름은 몸통 가운데에서 옆으로, 꼬리는 위치 핸들 (모양 전체가 따라 움직임)
    [CustomEditor(typeof(RigModelShape))]
    public class RigModelShapeEditor : UnityEditor.Editor
    {
        private const float BodyWidthRatio = 0.8f;     // 맞추기: 최대 폭의 이 비율 이상인 렌더러를 몸통으로 봄
        private const float HandleSize = 0.06f;        // 점 핸들 크기 (화면 크기 비율)

        private SerializedProperty tailProperty;
        private SerializedProperty axisProperty;
        private SerializedProperty lengthProperty;
        private SerializedProperty bodyStartProperty;
        private SerializedProperty bodyEndProperty;
        private SerializedProperty centerOfMassProperty;
        private SerializedProperty diameterProperty;

        void OnEnable()
        {
            tailProperty = serializedObject.FindProperty("tail");
            axisProperty = serializedObject.FindProperty("axis");
            lengthProperty = serializedObject.FindProperty("length");
            bodyStartProperty = serializedObject.FindProperty("bodyStart");
            bodyEndProperty = serializedObject.FindProperty("bodyEnd");
            centerOfMassProperty = serializedObject.FindProperty("centerOfMass");
            diameterProperty = serializedObject.FindProperty("diameter");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.LabelField("모델 로컬 단위. 씬에서 점을 끌어 조절할 수 있음", EditorStyles.miniLabel);

            EditorGUILayout.PropertyField(tailProperty, new GUIContent("꼬리", "찌고무 · 찌홀더에 붙는 점, 구멍찌는 아래 구멍"));
            EditorGUILayout.PropertyField(axisProperty, new GUIContent("축", "꼬리 → 머리 방향"));
            EditorGUILayout.PropertyField(lengthProperty, new GUIContent("길이", "꼬리 ~ 머리"));
            float length = Mathf.Max(0f, lengthProperty.floatValue);

            float start = bodyStartProperty.floatValue;
            float end = bodyEndProperty.floatValue;
            EditorGUILayout.MinMaxSlider(new GUIContent("몸통 구간", "부력을 갖는 구간 (꼬리에서)"), ref start, ref end, 0f, length);
            using (new EditorGUI.IndentLevelScope())
            {
                start = EditorGUILayout.FloatField("아래", start);
                end = EditorGUILayout.FloatField("위", end);
            }
            start = Mathf.Clamp(start, 0f, length);
            bodyStartProperty.floatValue = start;
            bodyEndProperty.floatValue = Mathf.Clamp(end, start, length);

            centerOfMassProperty.floatValue = EditorGUILayout.Slider(new GUIContent("무게중심", "꼬리에서"), centerOfMassProperty.floatValue, 0f, length);
            EditorGUILayout.PropertyField(diameterProperty, new GUIContent("지름", "몸통 지름"));
            serializedObject.ApplyModifiedProperties();

            var shape = (RigModelShape)target;
            EditorGUILayout.Space();
            if (shape.GetShape(out float shapeLength, out float bodyStart, out float bodyLength, out float diameter, out float centerDistance))
            {
                EditorGUILayout.HelpBox(
                    $"물리 값: 길이 {shapeLength * 1000f:F1}mm, 몸통 {bodyStart * 1000f:F1} ~ {(bodyStart + bodyLength) * 1000f:F1}mm, "
                    + $"지름 {diameter * 1000f:F1}mm, 무게중심 {centerDistance * 1000f:F1}mm", MessageType.None);
            }
            else
            {
                EditorGUILayout.HelpBox(
                    $"값이 범위 밖이라 물리는 장비 데이터 모양을 씀 (길이 {RigModelShape.MinLength * 1000f:F0}mm ~ {RigModelShape.MaxLength:F0}m, "
                    + $"지름 0 ~ {RigModelShape.MaxDiameter * 1000f:F0}mm, 몸통 길이 0 초과). 지금 길이 {shapeLength:F3}m, 지름 {diameter:F3}m",
                    MessageType.Warning);
            }

            if (GUILayout.Button(new GUIContent("모델에 맞추기", "자식 렌더러 경계로 꼬리 · 머리 · 몸통 · 지름을 잡음 (축 방향은 그대로, 무게중심은 같은 자리)")))
                FitToModel(shape);
        }

        void OnSceneGUI()
        {
            var shape = (RigModelShape)target;
            Vector3 direction = shape.Axis;
            if (direction == Vector3.zero)
                return;

            Transform transform = shape.transform;
            shape.GetScale(out float axisScale, out float sideScale);
            if (axisScale <= 0f || sideScale <= 0f)
                return;

            serializedObject.Update();
            Vector3 tailWorld = transform.TransformPoint(tailProperty.vector3Value);
            Vector3 axisWorld = transform.TransformVector(direction).normalized;
            RigModelShape.GetSideAxes(direction, out Vector3 sideLocal, out _);
            Vector3 sideWorld = transform.TransformVector(sideLocal).normalized;
            float length = lengthProperty.floatValue;

            EditorGUI.BeginChangeCheck();
            float head = DrawAxisHandle(tailWorld, axisWorld, axisScale, length, Color.yellow, "머리");
            float start = DrawAxisHandle(tailWorld, axisWorld, axisScale, bodyStartProperty.floatValue, Color.cyan, "몸통 아래");
            float end = DrawAxisHandle(tailWorld, axisWorld, axisScale, bodyEndProperty.floatValue, Color.cyan, "몸통 위");
            float center = DrawAxisHandle(tailWorld, axisWorld, axisScale, centerOfMassProperty.floatValue, Color.magenta, "무게중심");

            Vector3 middle = tailWorld + axisWorld * ((bodyStartProperty.floatValue + bodyEndProperty.floatValue) * 0.5f * axisScale);
            float radius = DrawSideHandle(middle, sideWorld, sideScale, diameterProperty.floatValue * 0.5f);

            Handles.color = Color.white;
            Handles.Label(tailWorld, " 꼬리");
            Vector3 movedTail = Handles.PositionHandle(tailWorld, Tools.pivotRotation == PivotRotation.Local ? transform.rotation : Quaternion.identity);
            if (EditorGUI.EndChangeCheck() == false)
                return;

            // 머리를 꼬리 아래로 끌어도 길이는 0 이상. 몸통 · 무게중심은 새 길이 안으로
            length = Mathf.Max(0f, head);
            start = Mathf.Clamp(start, 0f, length);
            lengthProperty.floatValue = length;
            bodyStartProperty.floatValue = start;
            bodyEndProperty.floatValue = Mathf.Clamp(end, start, length);
            centerOfMassProperty.floatValue = Mathf.Clamp(center, 0f, length);
            diameterProperty.floatValue = Mathf.Max(0f, radius * 2f);
            tailProperty.vector3Value = transform.InverseTransformPoint(movedTail);
            serializedObject.ApplyModifiedProperties();
        }

        // 축 위 점 핸들: 꼬리에서 거리(모델 로컬)를 받아 끈 뒤의 거리를 돌려줌
        static float DrawAxisHandle(Vector3 tailWorld, Vector3 axisWorld, float axisScale, float distance, Color color, string label)
        {
            Vector3 position = tailWorld + axisWorld * (distance * axisScale);
            Handles.color = color;
            Handles.Label(position, " " + label);
            Vector3 moved = Handles.Slider(position, axisWorld, HandleUtility.GetHandleSize(position) * HandleSize, Handles.SphereHandleCap, 0f);
            return Vector3.Dot(moved - tailWorld, axisWorld) / axisScale;
        }

        // 몸통 옆 점 핸들: 반지름(모델 로컬)을 받아 끈 뒤의 반지름을 돌려줌
        static float DrawSideHandle(Vector3 middle, Vector3 sideWorld, float sideScale, float radius)
        {
            Vector3 position = middle + sideWorld * (radius * sideScale);
            Handles.color = Color.cyan;
            Handles.Label(position, " 지름");
            Vector3 moved = Handles.Slider(position, sideWorld, HandleUtility.GetHandleSize(position) * HandleSize, Handles.CubeHandleCap, 0f);
            return Vector3.Dot(moved - middle, sideWorld) / sideScale;
        }

        // 자식 MeshFilter 메시 경계(꼭짓점 8 개)를 모델 로컬로 옮겨 모양을 잡음. 메시 Read/Write 가 꺼져 있어도 됨
        // - 꼬리 · 머리: 지금 축 방향의 최소 · 최대. 꼬리 가로 위치는 전체 경계 가운데
        // - 몸통: 축에 수직인 폭이 최대 폭의 80% 이상인 렌더러들의 축 범위. 지름은 최대 폭
        // - 무게중심: 같은 자리를 유지하고 새 길이 안으로 자름
        public static bool FitToModel(RigModelShape shape)
        {
            Vector3 direction = shape.Axis;
            if (direction == Vector3.zero)
                direction = Vector3.up;
            RigModelShape.GetSideAxes(direction, out Vector3 side, out Vector3 front);

            MeshFilter[] filters = shape.GetComponentsInChildren<MeshFilter>(true);
            int count = 0;
            var axialMin = new float[filters.Length];
            var axialMax = new float[filters.Length];
            var widths = new float[filters.Length];
            float tailAxial = float.PositiveInfinity, headAxial = float.NegativeInfinity;
            float sideMin = float.PositiveInfinity, sideMax = float.NegativeInfinity;
            float frontMin = float.PositiveInfinity, frontMax = float.NegativeInfinity;
            float maxWidth = 0f;
            Transform root = shape.transform;
            foreach (MeshFilter filter in filters)
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null)
                    continue;

                Bounds bounds = mesh.bounds;
                float aMin = float.PositiveInfinity, aMax = float.NegativeInfinity;
                float sMin = float.PositiveInfinity, sMax = float.NegativeInfinity;
                float fMin = float.PositiveInfinity, fMax = float.NegativeInfinity;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 local = bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                        (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                    Vector3 point = root.InverseTransformPoint(filter.transform.TransformPoint(local));
                    float a = Vector3.Dot(point, direction), s = Vector3.Dot(point, side), f = Vector3.Dot(point, front);
                    aMin = Mathf.Min(aMin, a); aMax = Mathf.Max(aMax, a);
                    sMin = Mathf.Min(sMin, s); sMax = Mathf.Max(sMax, s);
                    fMin = Mathf.Min(fMin, f); fMax = Mathf.Max(fMax, f);
                }

                axialMin[count] = aMin;
                axialMax[count] = aMax;
                widths[count] = ((sMax - sMin) + (fMax - fMin)) * 0.5f;
                maxWidth = Mathf.Max(maxWidth, widths[count]);
                tailAxial = Mathf.Min(tailAxial, aMin);
                headAxial = Mathf.Max(headAxial, aMax);
                sideMin = Mathf.Min(sideMin, sMin); sideMax = Mathf.Max(sideMax, sMax);
                frontMin = Mathf.Min(frontMin, fMin); frontMax = Mathf.Max(frontMax, fMax);
                count++;
            }

            if (count == 0 || maxWidth <= 0f || headAxial <= tailAxial)
            {
                Debug.LogWarning($"[RigModelShape] {shape.name} 아래에 맞출 메시가 없음");
                return false;
            }

            float bodyMin = float.PositiveInfinity, bodyMax = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                if (widths[i] < maxWidth * BodyWidthRatio)
                    continue;
                bodyMin = Mathf.Min(bodyMin, axialMin[i]);
                bodyMax = Mathf.Max(bodyMax, axialMax[i]);
            }

            var serialized = new SerializedObject(shape);
            SerializedProperty tail = serialized.FindProperty("tail");
            SerializedProperty centerOfMass = serialized.FindProperty("centerOfMass");
            float oldTailAxial = Vector3.Dot(tail.vector3Value, direction);
            float length = headAxial - tailAxial;
            float bodyStart = Mathf.Clamp(bodyMin - tailAxial, 0f, length);

            tail.vector3Value = direction * tailAxial + side * ((sideMin + sideMax) * 0.5f) + front * ((frontMin + frontMax) * 0.5f);
            serialized.FindProperty("axis").vector3Value = direction;
            serialized.FindProperty("length").floatValue = length;
            serialized.FindProperty("bodyStart").floatValue = bodyStart;
            serialized.FindProperty("bodyEnd").floatValue = Mathf.Clamp(bodyMax - tailAxial, bodyStart, length);
            serialized.FindProperty("diameter").floatValue = maxWidth;
            centerOfMass.floatValue = Mathf.Clamp(centerOfMass.floatValue + oldTailAxial - tailAxial, 0f, length);
            serialized.ApplyModifiedProperties();
            return true;
        }
    }
}
#endif
