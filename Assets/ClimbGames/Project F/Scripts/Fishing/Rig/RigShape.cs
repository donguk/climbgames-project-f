using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 몸체의 모양: 기준점에서 축을 따라 놓인 막대로 봄. 저항 · 부력 · 지면 접촉 계산에 씀
    // - 부력은 축 위 몸통 구간(BodyStart ~ BodyStart + BodyLength, 지름 Diameter)만 가짐
    // - 노드(봉돌 · 바늘 · 물고기): 기준점은 노드, 축은 늘 위(중력 반대). Height · Center 로 읽음 (Point 로 만듦)
    // - 경첩 몸체(찌): 기준점은 꼬리(연결구), 축은 꼬리 → 머리. Length 는 머리까지 (Stick 으로 만듦)
    // 질량은 노드 · 경첩 몸체가 가짐. 기본값(default)은 크기가 없는 점 (저항 · 부력 없음)
    public readonly struct RigShape
    {
        public const float MinHeight = 0.001f;  // 잠긴 비율을 재는 높이 하한 (m)
        public const float MinLength = 0.001f;  // 막대 길이 하한 (m)

        public readonly float Length;           // 기준점 ~ 끝(머리) 길이 (m): 경첩 몸체만 씀 (머리 지면 접촉 · 회전 관성)
        public readonly float BodyStart;        // 기준점에서 몸통 아래 끝까지 축 방향 거리 (m, 기준점 아래면 음수)
        public readonly float BodyLength;       // 몸통 길이 (m): 수면이 이 구간을 지나는 동안 잠긴 비율이 0 → 1
        public readonly float Diameter;         // 몸통 지름 (m): 저항을 계산하는 구, 0 이면 저항 없음
        public readonly float DragScale;        // 저항 배율 (구가 아닌 모양 보정)
        public readonly float Volume;           // 다 잠겼을 때 밀어내는 물의 부피 (m³), 0 이면 부력 없음

        // 노드 모양으로 읽을 때 (축이 위): 세로 길이와 몸체 중심이 노드보다 위에 있는 높이 (m, 아래면 음수)
        public float Height => BodyLength;
        public float Center => BodyStart + BodyLength * 0.5f;
        // 잠긴 비율을 재는 높이 (하한 적용)
        public float SubmergeHeight => Mathf.Max(MinHeight, Height);
        // 몸체 바닥이 노드보다 아래에 있는 거리 (m): 지면에서 노드를 이만큼 띄움
        public float BottomOffset => Mathf.Max(0f, Height * 0.5f - Center);

        RigShape(float length, float bodyStart, float bodyLength, float diameter, float volume, float dragScale)
        {
            Length = MathUtility.NonNegative(length);
            BodyStart = MathUtility.OrDefault(bodyStart, 0f);
            BodyLength = MathUtility.NonNegative(bodyLength);
            Diameter = MathUtility.NonNegative(diameter);
            Volume = MathUtility.NonNegative(volume);
            DragScale = MathUtility.NonNegative(dragScale);
        }

        // 노드 모양: 세로 길이 height, 몸체 중심이 노드보다 center 만큼 위
        public static RigShape Point(float diameter, float volume, float height, float center = 0f, float dragScale = 1f)
        {
            float bodyLength = MathUtility.NonNegative(height);
            float bodyStart = MathUtility.OrDefault(center, 0f) - bodyLength * 0.5f;
            return new RigShape(0f, bodyStart, bodyLength, diameter, volume, dragScale);
        }

        // 같은 부피의 구로 만든 노드 모양 (봉돌처럼 재질 밀도가 정해진 장비)
        public static RigShape Sphere(float mass, float density)
        {
            if (MathUtility.IsPositive(mass) == false || MathUtility.IsPositive(density) == false)
                return default;

            float volume = mass / density;
            float diameter = 2f * Mathf.Pow(volume * 3f / (4f * Mathf.PI), 1f / 3f);
            return Point(diameter, volume, diameter);
        }

        // 막대 모양 (경첩 몸체): 꼬리 ~ 머리 length, 몸통은 꼬리에서 bodyStart 부터 bodyLength
        // 몸통 길이가 0 이하면 몸통 시작부터 머리까지. 몸통은 막대 안으로 맞춤. 저항은 지름의 구 (배율 1)
        public static RigShape Stick(float length, float diameter, float volume, float bodyStart = 0f, float bodyLength = 0f)
        {
            float stick = Mathf.Max(MinLength, MathUtility.PositiveOr(length, MinLength));
            float start = Mathf.Clamp(MathUtility.NonNegative(bodyStart), 0f, stick - MinLength);
            float rest = stick - start;
            float body = bodyLength > 0f && float.IsFinite(bodyLength) ? Mathf.Clamp(bodyLength, MinLength, rest) : rest;
            return new RigShape(stick, start, body, diameter, volume, 1f);
        }
    }
}
