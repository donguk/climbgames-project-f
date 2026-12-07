using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public interface IFishingEvent
    {
        // 타입 구분이 필요한 경우
    }

    public static class FishingEvent
    {
        private static Dictionary<int, MessageBroker> _brokers = new Dictionary<int, MessageBroker>();
        public static MessageBroker GetBroker(int id)
        {
            if (_brokers.TryGetValue(id, out var broker) == false)
                _brokers[id] = broker = new MessageBroker();

            return broker;
        }


        // 이벤트

        public struct OnCastingTypeChanged : IFishingEvent
        {
            public CastingType type;
        }

        public struct OnCastingStarted : IFishingEvent
        {
            public float intensity;
        }

        // 채비를 던짐 (던지는 속도는 채비 물리의 CastPlanner 가 구한 값)
        public struct OnCastingThrow : IFishingEvent
        {
            public Vector3 velocity;
            public Vector3 target;      // 목표 지점 (캐스팅 라인 끝)
        }

        // 던진 채비가 처음 닿은 곳이 땅 (찌가 있든 없든 같은 경로)
        public struct OnRigGrounded : IFishingEvent
        {
            public Vector3 position;
        }

        // 던진 채비가 처음 물에 닿음 (찌가 있든 없든 같은 경로)
        public struct OnRigLanded : IFishingEvent
        {
            public float waterHeight;
            public Vector3 position;
        }

        // 물에 있던 채비(팁에 가장 가까운 장비)가 줄에 들려 물에서 빠짐 (입질 중이던 물고기는 떠남)
        public struct OnBaitLifted : IFishingEvent
        {
        }

        // 채비 회수 시작 (물고기는 어느 단계에서든 놓아줌)
        public struct OnRigRetrieved : IFishingEvent
        {
        }

        public struct OnFishBite : IFishingEvent
        {
            public HookedFish hookedFish;
        }

        public struct OnFightPatternChanged : IFishingEvent
        {
            public FishPatternState state;
        }

        public struct OnFishFlee : IFishingEvent
        {
        }

        public struct OnFishCaught : IFishingEvent
        {
            public HookedFish hookedFish;
        }

        public struct OnPullOut : IFishingEvent
        {
            public HookedFish hookedFish;
            public FishingRod rod;
        }

        public struct OnPullOutEnd : IFishingEvent
        {
        }
    }
}