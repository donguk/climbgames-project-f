using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 플레이어 입력: 입력 핸들러와 UI 만 씀, FSM 상태는 읽기만
    public class FishingInput
    {
        private Vector3 movement;
        private float pan;
        private float tilt;
        private float reel;
        private float castingIntensity;

        public Vector3 Movement => movement;
        public float Pan => pan;
        public float Tilt => tilt;
        public float Reel => reel;
        public bool IsReeling => reel > 0f;
        public float CastingIntensity => castingIntensity;

        public void SetMovement(float horizontal, float vertical)
        {
            movement = new Vector3(horizontal, 0f, vertical);
        }

        public void SetPan(float value)
        {
            pan = value;
        }

        public void SetTilt(float value)
        {
            tilt = value;
        }

        public void SetReeling(bool value)
        {
            reel = value ? 1f : 0f;
        }

        public void SetCastingIntensity(float value)
        {
            castingIntensity = value;
        }
    }
}
