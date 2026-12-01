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
            public Transform leftHandle;
        }

        public struct OnCastingStarted : IFishingEvent
        {
            public float intensity;
        }

        public struct OnCastingThrow : IFishingEvent
        {
            public Vector3 velocity;
        }

        public struct OnHookGrounded : IFishingEvent
        {
        }

        public struct OnBobberEnterWater : IFishingEvent
        {
            public float waterHeight;
        }

        public struct OnBobberLandedWater : IFishingEvent
        {
        }

        // 대기 중 줄에 들려 찌가 물에서 빠짐 (입질 중이던 물고기는 떠남)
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

        public struct OnFishSubmit : IFishingEvent
        {
            public HookedFish hookedFish;
        }

        public struct OnPullOut : IFishingEvent
        {
            public HookedFish hookedFish;
            public FishingRod rod;
        }

        public struct OnFishCatched : IFishingEvent
        {
        }
    }
}