using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 찌: 연결구에 꼬리로 매달림 (자리는 연결구를 따라감)
    // - 화면: 모델 모양(RigModelShape)의 꼬리가 연결구 노드에, 꼬리 → 머리 축이 물리가 푼 축에 맞음
    // - 물리: 모델 모양 값이 맞으면 길이 · 몸통 · 지름 · 무게중심은 모델 값으로 채움 (질량 · 부력은 그대로)
    [RequireComponent(typeof(RigModelShape))]
    public class FishingBobber : FishingLineItem<BobberData>
    {
        private RigModelShape shape;

        private RigModelShape Shape => shape != null ? shape : shape = GetComponent<RigModelShape>();

        // 모델 모양을 값에 옮김: 채비에 달 때, 플레이 중 모델 모양을 고쳤을 때
        internal void ReadModelShape()
        {
            if (Shape.GetShape(out float length, out float bodyStart, out float bodyLength, out float diameter, out float centerOfMass) == false)
            {
                Debug.LogWarning($"[FishingBobber] {name} 의 모델 모양(RigModelShape) 값이 범위 밖이라 장비 데이터 모양을 씀");
                return;
            }

            Data.SetModelShape(length, bodyStart, bodyLength, diameter, centerOfMass);
            MarkChanged();
        }

        // 물리 축이 이미 매끄러워 회전 속도 상한을 두지 않음
        internal override void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            Place(position, bodyAxis, Shape.Tail, Shape.Axis, 360f);
        }
    }
}
