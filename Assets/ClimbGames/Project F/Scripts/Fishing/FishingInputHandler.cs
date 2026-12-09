using ClimbGames.UI;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClimbGames.ProjectF
{
    public class FishingInputHandler : MonoBehaviour
    {
        [SerializeField] private float sensitivity = 0.04f;
        [SerializeField] private Vector2 tiltLimit = new Vector2(-30f, 30f);
        [SerializeField] private Vector2 pitchingTiltLimit = new Vector2(-15f, 15f);

        private InputAction touchAction;
        private InputAction touchPosition;
        private InputAction touchDelta;
        private InputAction moveAction;
        private InputAction dragUpAction;
        private InputAction dragDownAction;
        private FishingPlayer player;
        private PlayerModel playerModel;

        private bool isPressed;
        private float rawTilt;
        private Vector2 currentTiltLimit;
        private CinemachinePanTilt cameraPanTilt;
        private float cameraStartTilt;
        private VariableJoystick joystick;

        private bool IsPitchingMode => playerModel != null &&
                                        playerModel.CastingType.CurrentValue == CastingType.Pitching &&
                                        playerModel.FishingState.CurrentValue == FishingState.Idle;
        public Vector2 RotationDelta { get; private set; }
        public float ReelingInput { get; private set; }
        public float CastingIntensity { get; private set; }

        protected void Awake()
        {
            var map = InputSystem.actions.FindActionMap("Fishing");
            if (map != null)
            {
                map.Enable();
                touchAction = map.FindAction("Touch");
                touchPosition = map.FindAction("Touch Position");
                touchDelta = map.FindAction("Touch Delta");
                moveAction = map.FindAction("Move");
                dragUpAction = map.FindAction("Drag Up");
                dragDownAction = map.FindAction("Drag Down");
            }

            player = FishingPlayerManager.Instance.LocalPlayer;
            playerModel = player.Model;
            if (CameraController.Instance.TryGetCinemachineCamera("Fishing", out var camera))
            {
                cameraPanTilt = camera.GetComponent<CinemachinePanTilt>();
                cameraStartTilt = cameraPanTilt.TiltAxis.Value;
            }

            var layer = UIManager.Instance.GetLayer(UILayer.View);
            var ui = layer.GetComponentInChildren<UIPanelFishing>();
            if (ui != null)
                joystick = ui.Joystick;
        }

        void Update()
        {
            if (touchAction != null)
            {
                if (touchAction.WasPressedThisFrame())
                {
                    var position = touchPosition.ReadValue<Vector2>();
                    if (position.x > Screen.width * 0.5f && position.y > 0 && position.x < Screen.width && position.y < Screen.height)
                        isPressed = true;
                }

                if (touchAction.WasReleasedThisFrame())
                {
                    isPressed = false;
                    RotationDelta = Vector2.zero;
                }

                if (isPressed)
                {
                    RotationDelta = touchDelta.ReadValue<Vector2>();

                    playerModel.Input.SetPan(Mathf.Repeat(playerModel.Input.Pan + RotationDelta.x * sensitivity, 360f));

                    rawTilt -= RotationDelta.y * sensitivity;
                    rawTilt = Mathf.Clamp(rawTilt, tiltLimit.x, tiltLimit.y);
                }

                Vector2 targetTiltLimit = IsPitchingMode ? pitchingTiltLimit : tiltLimit;
                currentTiltLimit = Vector2.Lerp(currentTiltLimit, targetTiltLimit, 5f * Time.deltaTime);
                playerModel.Input.SetTilt(Mathf.Clamp(rawTilt, currentTiltLimit.x, currentTiltLimit.y));

                if (cameraPanTilt != null)
                {
                    // 캐릭터 제한을 넘어서는 초과 틸트량 산출
                    float extraTilt = rawTilt - playerModel.Input.Tilt;
                    cameraPanTilt.TiltAxis.Value = cameraStartTilt + extraTilt;
                }

                //
                Vector2 movement = Vector2.zero;
                if (joystick != null)
                    movement = joystick.Direction;

                if (moveAction != null)
                {
                    Vector2 delta = moveAction.ReadValue<Vector2>();
                    if (delta.sqrMagnitude > movement.sqrMagnitude)
                        movement = delta;
                }

                playerModel.Input.SetMovement(movement.x, movement.y);
            }

            // 드랙 노브: 상태와 무관하게 (파이팅 중에도) 조절
            if (dragUpAction != null && dragUpAction.WasPressedThisFrame())
                playerModel.AdjustDrag(1);
            if (dragDownAction != null && dragDownAction.WasPressedThisFrame())
                playerModel.AdjustDrag(-1);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            UpdateDebugKeys();
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 테스트: C → 잡음 연출, L → 입질 (낚시 화면일 때만)
        void UpdateDebugKeys()
        {
            if (Keyboard.current == null || WorldManager.Instance.CurrentMode.CurrentValue != WorldMode.Fishing)
                return;

            if (Keyboard.current.cKey.wasReleasedThisFrame)
                player.DebugChangeState(FishingState.Catching);

            if (Keyboard.current.lKey.wasReleasedThisFrame)
                player.DebugChangeLifeState(FishLifeState.Lured);

            if (Keyboard.current.pKey.wasReleasedThisFrame)
                EditorApplication.isPaused = !EditorApplication.isPaused;
        }
#endif
    }
}