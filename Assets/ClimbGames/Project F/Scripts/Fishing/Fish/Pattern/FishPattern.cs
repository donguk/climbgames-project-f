using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 물고기 행동 시퀀서 (입질, 파이팅을 구분하지 않음)
    // - Load: 물고기가 쓸 클립 asset 을 키당 한 번 불러옴 (Addressables 가 참조 수를 셈, 로드한 만큼 Release)
    // - Play: 생애 단계 상태가 OnEnter 에서 시퀀스(키 목록)와 끝난 뒤 규칙을 주면 FishPatternStateMachine 으로 실행
    // - 다음 클립은 고르기와 전환을 MoveNext/BreakOut 한곳에서 함: 시퀀스 위치는 실제로 전환할 때만 바뀜
    public class FishPattern : IDisposable
    {
        private const string AddressFormat = "PatternClip/{0}.asset";
        private const int MaxRepeat = 2;    // Random 모드에서 같은 타입 연속 최대 횟수

        private readonly Dictionary<string, FishPatternClip> clips = new Dictionary<string, FishPatternClip>();
        private readonly List<FishPatternClip> sequence = new List<FishPatternClip>();
        private FishPatternEndMode endMode;
        private int index;                  // 지금 실행 중인 시퀀스 위치
        private int repeatCount;            // 같은 타입 연속 횟수 (Random 모드 연속 제한용)
        private bool finished;
        private FishModel model;            // Random 모드 가중치의 스태미나
        private FishLandedClip landedClip;  // 땅·얕은 물에서 끼어드는 클립 (FishSpec.landedClip, 시퀀스에는 없음)
        private readonly FishPatternStateMachine machine = new FishPatternStateMachine();  // 물고기마다 재사용 (Stop 후 다시 Play)

        public FishPatternStateMachine Machine => machine;  // 생애 주기 머신의 자식으로 연결 (FishingPlayer)
        public FishPatternClip Current => machine.Current?.Clip;
        public FishPatternStateMachine.PatternStateBase CurrentState => machine.Current;
        public bool IsPlaying => machine.CurrentState != null && finished == false;
        public bool IsFinished => finished;         // Once 시퀀스를 끝까지 돌았음
        public bool HasClips => clips.Count > 0;
        public bool HasLandedClip => landedClip != null;

        public FishPattern(FishingContext context)
        {
            machine.Setup(context, this);
        }

        // spec 이 쓰는 클립(biteClips + fightClips + landedClip)을 모두 불러옴. 하나도 없으면 false
        public bool Load(FishSpec spec)
        {
            Dispose();

            if (spec == null)
                return false;

            LoadKeys(spec.biteClips);
            LoadKeys(spec.fightClips);
            LoadKeys(new[] { spec.landedClip });

            if (string.IsNullOrEmpty(spec.landedClip) == false && clips.TryGetValue(spec.landedClip, out var clip))
            {
                landedClip = clip as FishLandedClip;
                if (landedClip == null)
                    Debug.LogError($"[FishPattern] '{spec.landedClip}' 은 FishLandedClip 이 아닙니다.");
            }

            return clips.Count > 0;
        }

        void LoadKeys(string[] keys)
        {
            if (keys == null)
                return;

            foreach (string key in keys)
            {
                if (string.IsNullOrEmpty(key) || clips.ContainsKey(key))
                    continue;

                // 실패하면 AssetManager 가 키와 이유를 로그로 남기고 핸들을 해제한 뒤 null 을 돌려줌
                var clip = AssetManager.LoadAsset<FishPatternClip>(string.Format(AddressFormat, key));
                if (clip != null)
                    clips.Add(key, clip);
            }
        }

        // 여러 번 불러도 안전. 클립만 해제하고 머신은 남겨서 다음 물고기에 재사용
        public void Dispose()
        {
            Stop();

            foreach (var clip in clips.Values)
                AssetManager.Release(clip);

            clips.Clear();
            landedClip = null;
        }

        // 시퀀스를 다시 만들고 첫 클립부터 실행 (유효한 클립이 없으면 false)
        // T: 이 시퀀스에 들어갈 수 있는 클립 타입 (입질은 BiteClip, 파이팅은 FightClip). 다른 타입은 빼고 LogError
        public bool Play<T>(IReadOnlyList<string> keys, FishPatternEndMode mode, HookedFish fish, FishModel model)
            where T : FishPatternClip
        {
            Stop();

            sequence.Clear();
            if (keys != null)
            {
                for (int i = 0; i < keys.Count; ++i)
                {
                    if (string.IsNullOrEmpty(keys[i]) || clips.TryGetValue(keys[i], out var clip) == false)
                        continue;

                    if (clip is T == false)
                    {
                        Debug.LogError($"[FishPattern] '{keys[i]}' 은 {typeof(T).Name} 가 아니라서 시퀀스에서 뺍니다.");
                        continue;
                    }

                    // Landed 는 땅에 올라올 때만 끼어듦 (시퀀스로 돌면 땅이 아닌데 퍼덕이고 바로 Resume 됨)
                    if (clip.Type == FishPatternState.Landed)
                    {
                        Debug.LogError($"[FishPattern] '{keys[i]}' 은 Landed 클립이라 시퀀스에서 뺍니다. (FishSpec.landedClip 에 지정)");
                        continue;
                    }

                    sequence.Add(clip);
                }
            }

            endMode = mode;
            index = 0;
            repeatCount = 1;
            finished = false;
            this.model = model;

            if (sequence.Count == 0)
                return false;

            machine.Play(fish, model, sequence[0]);
            return true;
        }

        // 지금 클립을 Exit 하고 정지 (상태 목록은 유지)
        public void Stop()
        {
            machine.Stop();
        }

        // 시퀀스에 쓸 수 있는 T 타입 클립이 하나라도 로드되어 있는지 (물고기를 만들기 전에 확인)
        public bool HasAny<T>(IReadOnlyList<string> keys) where T : FishPatternClip
        {
            if (keys == null)
                return false;

            for (int i = 0; i < keys.Count; ++i)
            {
                if (string.IsNullOrEmpty(keys[i]) == false && clips.TryGetValue(keys[i], out var clip) && clip is T)
                    return true;
            }

            return false;
        }

        // 지금 클립이 끝났을 때 (패턴 상태가 부름): 다음 클립으로 전환, Once 가 끝이면 정지
        internal void MoveNext()
        {
            if (SelectNext(out int next))
                ChangeClip(next);
            else
                Finish();
        }

        // 지금 클립을 일찍 끝냄 (Rest 탈출): 다른 타입 클립이 있으면 전환하고 true, 없으면 아무것도 바꾸지 않고 false
        // 고르기와 전환을 함께 하므로 조건이 이어지는 동안 매 스텝 불려도 시퀀스 위치가 넘어가지 않음
        internal bool BreakOut()
        {
            if (SelectBreakOut(out int next) == false)
                return false;

            ChangeClip(next);
            return true;
        }

        // 땅·얕은 물에 올라옴: 지금 클립을 멈추고 Landed 클립으로 (시퀀스 위치·연속 횟수는 그대로). Landed 클립이 없으면 false
        internal bool Interrupt()
        {
            if (landedClip == null || sequence.Count == 0)
                return false;

            machine.ChangeState(landedClip.Type, new ClipParam(landedClip));
            return true;
        }

        // 물로 돌아옴: 끼어들기 전 시퀀스 위치의 클립을 처음부터 다시 (클립 진행 시간은 버림)
        internal void Resume()
        {
            if (sequence.Count == 0)
                return;

            var clip = sequence[index];
            machine.ChangeState(clip.Type, new ClipParam(clip), restartIfSame: true);
        }

        // 시퀀스 위치를 바꾸고 그 클립으로 전환 (실제 전환은 여기 하나, 같은 타입이면 다시 진입)
        void ChangeClip(int next)
        {
            var clip = sequence[next];
            repeatCount = clip.Type == sequence[index].Type ? repeatCount + 1 : 1;
            index = next;
            machine.ChangeState(clip.Type, new ClipParam(clip), restartIfSame: true);
        }

        // Once 시퀀스가 끝났을 때: 마지막 클립을 Exit 하고 정지 (입질 pull 도 여기서 정리)
        // 생애 단계 상태가 IsFinished 를 보고 다음 단계로. 패턴 상태 OnFixedUpdate 의 마지막에서 불리므로 이후에 도는 코드 없음
        void Finish()
        {
            finished = true;
            machine.Stop();
        }

        // 다음 클립 위치. Loop: 다음 칸(끝이면 처음), Once: 끝이면 false, Random: 가중치와 같은 타입 연속 제한
        bool SelectNext(out int next)
        {
            next = index;
            if (sequence.Count == 0)
                return false;

            switch (endMode)
            {
                case FishPatternEndMode.Random:
                    next = PickRandom(repeatCount, null);
                    return true;
                case FishPatternEndMode.Once:
                    next = index + 1;
                    return next < sequence.Count;
                default:
                    next = (index + 1) % sequence.Count;
                    return true;
            }
        }

        // 일찍 끝낼 때 갈 위치 (지금 타입과 다른 클립만). Loop/Once: 다음 칸부터 다른 타입의 첫 클립, Random: Run 우선 → 다른 타입
        bool SelectBreakOut(out int next)
        {
            next = index;
            if (sequence.Count == 0)
                return false;

            FishPatternState currentType = sequence[index].Type;

            if (endMode == FishPatternEndMode.Random)
            {
                int pick = PickRandom(0, FishPatternState.Run);
                if (pick < 0 || sequence[pick].Type == currentType)
                    pick = PickRandom(0, null, currentType);
                if (pick < 0 || sequence[pick].Type == currentType)
                    return false;

                next = pick;
                return true;
            }

            int count = sequence.Count;
            for (int step = 1; step < count; ++step)
            {
                int i = index + step;
                if (endMode == FishPatternEndMode.Once && i >= count)
                    break;

                i %= count;
                if (sequence[i].Type != currentType)
                {
                    next = i;
                    return true;
                }
            }

            return false;
        }

        // 가중치 랜덤 (EvaluateWeight). onlyType 이 있으면 그 타입만, excludeType 이 있으면 그 타입은 빼고
        // repeat 가 MaxRepeat 이상이면 지금 타입은 뺌. 고를 게 없으면 -1 (연속 제한 때문이면 제한 없이 다시)
        int PickRandom(int repeat, FishPatternState? onlyType, FishPatternState? excludeType = null)
        {
            float stamina = model != null ? model.Stamina : 1f;
            FishPatternState currentType = sequence[index].Type;
            FishPatternState? blocked = repeat >= MaxRepeat ? currentType : (FishPatternState?)null;

            int pick = PickWeighted(stamina, onlyType, excludeType, blocked);
            if (pick < 0 && blocked.HasValue)
                pick = PickWeighted(stamina, onlyType, excludeType, null);
            if (pick < 0 && onlyType.HasValue == false && excludeType.HasValue == false)
                pick = index;   // 가중치가 모두 0 이면 지금 클립 다시

            return pick;
        }

        // 가중치 0 이하·NaN·무한대는 WeightedRandom 이 제외, 고를 게 없으면 -1 (할당 없음: 값은 state 로 넘김)
        int PickWeighted(float stamina, FishPatternState? onlyType, FishPatternState? excludeType, FishPatternState? blocked)
        {
            return WeightedRandom.Pick(sequence.Count, (sequence, stamina, onlyType, excludeType, blocked),
                static (i, s) => GetWeight(s.sequence[i], s.stamina, s.onlyType, s.excludeType, s.blocked));
        }

        static float GetWeight(FishPatternClip clip, float stamina, FishPatternState? onlyType, FishPatternState? excludeType, FishPatternState? blocked)
        {
            FishPatternState type = clip.Type;
            if (onlyType.HasValue && type != onlyType.Value)
                return 0f;
            if (excludeType.HasValue && type == excludeType.Value)
                return 0f;
            if (blocked.HasValue && type == blocked.Value)
                return 0f;

            return clip.EvaluateWeight(stamina);
        }
    }
}
