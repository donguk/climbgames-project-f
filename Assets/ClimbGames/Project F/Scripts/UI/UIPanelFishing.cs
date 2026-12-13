using UnityEngine;
using ClimbGames.UI;
using UnityEngine.UI;
using TMPro;
using R3;
using R3.Triggers;

namespace ClimbGames.ProjectF
{
    [DefaultExecutionOrder(-1)]
    public class UIPanelFishing : UIBase
    {
        enum CastingState
        {
            None,
            Loading,
            Throw,
            Landing,
        }

        [SerializeField] private VariableJoystick ui_joystick;
        [SerializeField] private Button btn_casting;
        [SerializeField] private Slider sld_casting_gauge;
        [SerializeField] private TMP_Text txt_casting;
        [SerializeField] private Button btn_reeling;
        [SerializeField] private Toggle tgl_casting_type;
        [SerializeField] private TMP_Text txt_casting_type;
        [SerializeField] private Slider sld_tension_gauge;
        [SerializeField] private TMP_Text txt_tension_value;
        [SerializeField] private Button btn_get;
        [SerializeField] private TMP_Text txt_line_length;
        [SerializeField] private Button btn_drag_up;
        [SerializeField] private Button btn_drag_down;
        [SerializeField] private TMP_Text txt_drag;
        [SerializeField] private GameObject obj_drag_warning;   // 노브가 줄 강도 이상: 드랙이 줄을 지켜 주지 못함

        private CastingState castingState = CastingState.None;
        private int loadingDirection = 1;
        private float loadingValue;
        private FishingPlayer localPlayer;

        public VariableJoystick Joystick => ui_joystick;

        void OnEnable()
        {
            SetCastingState(CastingState.None);
        }

        void Start()
        {
            localPlayer = FishingPlayerManager.Instance.LocalPlayer;

            localPlayer.Model.FishingState.Subscribe(_ => OnChangeFishingState(_)).AddTo(this);
            btn_casting.OnClickAsObservable().Subscribe(_ => OnClickCasting()).AddTo(this);

            SetCastingType(localPlayer.Model.CastingType.CurrentValue);
            tgl_casting_type.OnValueChangedAsObservable().Subscribe(_ =>
            {
                CastingType type = _ ? CastingType.OverHead : CastingType.Pitching;
                localPlayer.Model.ChangeCastingType(type);
                SetCastingType(type);
            }).AddTo(this);

            btn_reeling.OnPointerDownAsObservable().Subscribe(_ => localPlayer.Model.Input.SetReeling(true)).AddTo(this);
            btn_reeling.OnPointerUpAsObservable().Subscribe(_ => localPlayer.Model.Input.SetReeling(false)).AddTo(this);

            localPlayer.MessageBroker.Receive<FishingEvent.OnPullOutEnd>().Subscribe(_ => btn_get.gameObject.SetActive(true)).AddTo(this);
            btn_get.OnClickAsObservable().Subscribe(_ => localPlayer.TakeHookedFish()).AddTo(this);

            localPlayer.Model.LineLength.Subscribe(_ => txt_line_length.text = $"{_:0.##}m").AddTo(this);

            // 드랙 노브 (파이팅 중에도 조절)
            if (btn_drag_up != null)
                btn_drag_up.OnClickAsObservable().Subscribe(_ => localPlayer.Model.AdjustDrag(1)).AddTo(this);
            if (btn_drag_down != null)
                btn_drag_down.OnClickAsObservable().Subscribe(_ => localPlayer.Model.AdjustDrag(-1)).AddTo(this);
            localPlayer.Model.DragKg.Subscribe(_ => OnChangeDrag()).AddTo(this);
            localPlayer.Model.DragWarningKg.Subscribe(_ => OnChangeDrag()).AddTo(this);
        }

        void OnChangeDrag()
        {
            if (txt_drag != null)
                txt_drag.text = $"Drag {localPlayer.Model.DragKg.CurrentValue:0.00}kg";
            if (obj_drag_warning != null)
                obj_drag_warning.SetActive(localPlayer.Model.IsDragOverLine);
        }

        void Update()
        {
            switch (castingState)
            {
                case CastingState.Loading:
                    {
                        loadingValue += Time.deltaTime * loadingDirection / (loadingDirection > 0 ? 0.8f : 1.2f);

                        if (loadingValue >= 1f)
                            loadingDirection = -1;
                        else if (loadingValue <= 0f)
                            loadingDirection = 1;

                        sld_casting_gauge.value = loadingValue;
                        localPlayer.Model.Input.SetCastingIntensity(loadingValue);
                        break;
                    }
            }

            if (localPlayer.Model.FishingState.CurrentValue == FishingState.Fighting)
            {
                LineTensionModel tension = localPlayer.Model.Tension;

                // 게이지는 표시 전용 (장력 / 줄 강도), 텍스트는 실제 장력 (kg)
                sld_tension_gauge.value = tension.Gauge;
                txt_tension_value.text = $"{tension.LineForce / FishingPhysics.KgToNewton:0.0}kg";
            }

            // 이동 입력은 FishingInputHandler 가 조이스틱(Joystick)과 키보드를 합쳐 씀 (쓰는 곳이 둘이면 Update 순서에 따라 키보드 입력이 지워짐)
        }

        void SetCastingState(CastingState state)
        {
            castingState = state;
            switch (castingState)
            {
                case CastingState.None:
                    {
                        btn_casting.gameObject.SetActive(true);
                        btn_casting.interactable = true;
                        sld_casting_gauge.gameObject.SetActive(false);
                        txt_casting.text = "Casting";

                        btn_get.gameObject.SetActive(false);
                        break;
                    }
                case CastingState.Loading:
                    {
                        sld_casting_gauge.gameObject.SetActive(true);
                        txt_casting.text = "Throw";

                        loadingDirection = 1;
                        loadingValue = 0f;
                        break;
                    }
                case CastingState.Throw:
                    {
                        btn_casting.interactable = false;
                        localPlayer.StartCasting(loadingValue);
                        break;
                    }
                case CastingState.Landing:
                    {
                        btn_casting.gameObject.SetActive(false);
                        sld_casting_gauge.gameObject.SetActive(false);
                        break;
                    }
            }
        }

        void SetCastingType(CastingType type)
        {
            tgl_casting_type.SetIsOnWithoutNotify(type == CastingType.OverHead);
            txt_casting_type.text = $"{type}";
        }

        void OnClickCasting()
        {
            switch (castingState)
            {
                case CastingState.None:
                    {
                        if (localPlayer.Model.CastingType.CurrentValue == CastingType.OverHead)
                            SetCastingState(CastingState.Loading);
                        else
                            SetCastingState(CastingState.Throw);
                        break;
                    }
                case CastingState.Loading:
                    {
                        SetCastingState(CastingState.Throw);
                        break;
                    }
            }
        }

        void OnChangeFishingState(FishingState state)
        {
            switch (state)
            {
                case FishingState.Idle: SetCastingState(CastingState.None); break;
                case FishingState.Waiting: SetCastingState(CastingState.Landing); break;
            }

            if (state == FishingState.Fighting)
            {
                sld_tension_gauge.gameObject.SetActive(true);
            }
            else
            {
                sld_tension_gauge.gameObject.SetActive(false);
            }
        }
    }
}