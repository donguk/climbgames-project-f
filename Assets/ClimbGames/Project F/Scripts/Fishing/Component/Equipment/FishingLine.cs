using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄: 원줄이나 목줄 (채비에 달 때 정함). 모델은 없고, 화면 줄은 이 오브젝트의 LineRenderer 로 자기 구간을 그림 (FishingLineView)
    public class FishingLine : FishingLineView
    {
        [Tooltip("목줄: 가장 아래 도래 밑 구간에만 씀")]
        [SerializeField, ReadOnly] private bool isLeader;

        public bool IsLeader
        {
            get => isLeader;
            internal set => isLeader = value;
        }
    }
}
