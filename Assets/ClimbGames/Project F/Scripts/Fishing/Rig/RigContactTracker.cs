using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public enum RigContactKind
    {
        EnteredWater,   // 물에 들어감
        Grounded,       // 땅에 닿음
        LeftWater,      // 물에 들어가 있던 노드가 수면 위로 들림
    }

    public readonly struct RigContact
    {
        public readonly RigContactKind Kind;
        public readonly RigNode Node;
        public readonly Vector3 Position;
        public readonly float WaterHeight;      // 수면 높이 (m, EnteredWater · LeftWater 일 때)

        public RigContact(RigContactKind kind, RigNode node, Vector3 position, float waterHeight)
        {
            Kind = kind;
            Node = node;
            Position = position;
            WaterHeight = waterHeight;
        }
    }

    // 스텝마다 노드의 물·땅 접촉 변화를 보고 사건을 한 번씩 냄
    // - 위치 고정 노드(손)와 로드 팁은 보지 않음
    // - Arm 을 부르면(던질 때) 그 순간 물·땅에 닿아 있던 노드는 한 번 공중에 뜬 뒤에만 판정
    // - 물에서 나옴은 수면 위 liftHeight 만큼 들려야 판정 (수면에서 출렁이는 것으로 들어감·나옴이 되풀이되지 않게)
    public class RigContactTracker
    {
        private class NodeState
        {
            public RigNode node;
            public bool isWet;          // 물에 들어간 것으로 판정된 상태
            public bool wasOnGround;
            public bool isArmed;        // 접촉을 판정할 수 있음
            public bool isSeen;
        }

        private readonly List<NodeState> states = new List<NodeState>();
        private readonly List<RigContact> contacts = new List<RigContact>();
        private float liftHeight;

        // 이번 Update 에서 생긴 사건
        public IReadOnlyList<RigContact> Contacts => contacts;

        // 물에서 나옴으로 볼 높이 (m, 수면 위)
        public float LiftHeight
        {
            get => liftHeight;
            set => liftHeight = MathUtility.NonNegative(value);
        }

        // 기록을 지움 (채비를 다시 만들 때)
        public void Clear()
        {
            states.Clear();
            contacts.Clear();
        }

        // 지금 접촉 상태를 사건 없이 받아들임 (채비를 만든 직후)
        public void Sync(RigSimulation simulation)
        {
            states.Clear();
            contacts.Clear();
            if (simulation == null)
                return;

            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (IsTracked(simulation, nodes[i]))
                    states.Add(new NodeState { node = nodes[i], isWet = simulation.IsInWater(nodes[i]), wasOnGround = nodes[i].IsOnGround, isArmed = true });
            }
        }

        // 던질 때: 지금 물·땅에 닿아 있는 노드는 한 번 공중에 뜬 뒤에만 판정
        public void Arm(RigSimulation simulation)
        {
            Sync(simulation);
            for (int i = 0; i < states.Count; i++)
            {
                NodeState state = states[i];
                state.isArmed = state.isWet == false && state.wasOnGround == false;
                state.isWet = false;
                state.wasOnGround = false;
            }
        }

        // 스텝 뒤에 부름: 지난 Update 와 달라진 접촉을 Contacts 에 담음
        public void Update(RigSimulation simulation)
        {
            contacts.Clear();
            if (simulation == null)
                return;

            for (int i = 0; i < states.Count; i++)
                states[i].isSeen = false;

            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (IsTracked(simulation, node) == false)
                    continue;

                NodeState state = Find(node);
                if (state == null)
                {
                    // 새로 들어온 노드는 지금 상태에서 시작
                    states.Add(new NodeState { node = node, isWet = simulation.IsInWater(node), wasOnGround = node.IsOnGround, isArmed = true, isSeen = true });
                    continue;
                }

                state.isSeen = true;
                bool isInWater = simulation.IsInWater(node);
                bool isOnGround = node.IsOnGround;

                if (state.isArmed == false)
                {
                    if (isInWater == false && isOnGround == false)
                        state.isArmed = true;
                    continue;
                }

                Vector3 position = node.Position;
                if (isInWater && state.isWet == false)
                {
                    state.isWet = true;
                    contacts.Add(new RigContact(RigContactKind.EnteredWater, node, position, node.WaterHeight));
                }
                else if (state.isWet && isInWater == false && (node.HasWater == false || position.y > node.WaterHeight + liftHeight))
                {
                    state.isWet = false;
                    contacts.Add(new RigContact(RigContactKind.LeftWater, node, position, node.HasWater ? node.WaterHeight : float.NegativeInfinity));
                }

                if (isOnGround && state.wasOnGround == false)
                    contacts.Add(new RigContact(RigContactKind.Grounded, node, position, float.NegativeInfinity));
                state.wasOnGround = isOnGround;
            }

            // 빠진 노드의 기록을 지움
            for (int i = states.Count - 1; i >= 0; i--)
            {
                if (states[i].isSeen == false)
                    states.RemoveAt(i);
            }
        }

        // 노드가 물에 들어간 것으로 판정된 상태인지
        public bool IsWet(RigNode node)
        {
            NodeState state = Find(node);
            return state != null && state.isWet;
        }

        static bool IsTracked(RigSimulation simulation, RigNode node)
        {
            return node.IsKinematic == false && (simulation.Rod == null || simulation.Rod.Tip != node);
        }

        NodeState Find(RigNode node)
        {
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].node == node)
                    return states[i];
            }

            return null;
        }
    }
}
