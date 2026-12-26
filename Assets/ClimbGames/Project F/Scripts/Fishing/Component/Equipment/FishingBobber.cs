using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 찌의 공통 부분: 데이터와 찌 몸체(Body). 줄에 다는 방식마다 상속해서 자기 링크를 가지고 Mount · Body 를 놓음
    // - FishingInlineBobber 줄이 몸통을 지남, FishingSnapBobber 스냅에 검, FishingTubeBobber 고무관에 꽂음
    // - 물리: 모델 모양(Body 의 RigModelShape) 값이 맞으면 길이 · 몸통 · 지름 · 무게중심은 모델 값으로 채움 (질량 · 부력은 그대로)
    public abstract class FishingBobber : FishingLineItem<BobberData>
    {
        private RigModelShape shape;

        // 찌 몸체 (모델 모양이 있는 오브젝트)
        public Transform Body => Shape.transform;
        // 꼭 필요한 링크가 다 있음. 없으면 채비에 달리지 않음
        protected virtual bool IsComplete => Shape != null;
        protected RigModelShape Shape => shape != null ? shape : shape = GetComponentInChildren<RigModelShape>(true);

        protected virtual void Awake()
        {
            if (IsComplete == false)
                Debug.LogError($"[{GetType().Name}] {name} 에 찌 몸체의 모델 모양(RigModelShape)이나 필요한 링크가 없어 쓸 수 없음");
        }

        // 필요한 링크나 줄에 다는 부분의 값이 없으면 받지 않음 (놓을 수 없는 찌를 달지 않게)
        public override bool SetData(RigGearData value)
        {
            if (IsComplete == false || value is not BobberData { mount: not null })
                return false;

            return base.SetData(value);
        }

        // 모델 모양을 값에 옮김: 채비에 달 때, 플레이 중 모델 모양을 고쳤을 때
        internal void ReadModelShape()
        {
            if (Shape.GetShape(out float length, out float bodyStart, out float bodyLength, out float diameter, out float centerOfMass) == false)
            {
                Debug.LogWarning($"[{GetType().Name}] {name} 의 모델 모양(RigModelShape) 값이 범위 밖이라 장비 데이터 모양을 씀");
                return;
            }

            Data.SetModelShape(length, bodyStart, bodyLength, diameter, centerOfMass);
            MarkChanged();
        }

        // 종류마다 Mount 와 Body 를 놓음. 물리 축이 이미 매끄러워 찌 몸체에는 회전 속도 상한을 두지 않음
        internal abstract override void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime);

        // 원점(노드)과 Mount 를 줄 방향으로 놓음. 몸체는 따라 돌지 않음. 돌려주는 값: 몸체가 향할 찌 축 (물리 축이 없으면 지금 방향)
        protected Vector3 PlaceMount(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            Quaternion bodyRotation = Body.rotation;
            base.Follow(position, toUpper, toLower, bodyAxis, deltaTime);
            Body.rotation = bodyRotation;

            Vector3 axis = SafeNormalize(bodyAxis);
            return axis != Vector3.zero ? axis : Body.TransformDirection(Shape.Axis);
        }

        // 몸체의 꼬리를 tail 에, 꼬리 → 머리 축을 axis 로
        protected void PlaceBody(Vector3 tail, Vector3 axis)
        {
            Align(Body, tail, axis, Shape.Tail, Shape.Axis, 360f);
        }
    }
}
