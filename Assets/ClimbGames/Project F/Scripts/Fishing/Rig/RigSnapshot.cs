using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 한 스텝의 결과 복사본: 화면·진단이 시뮬레이션을 직접 건드리지 않고 이것만 읽음
    // 목록은 다시 쓰므로 매 스텝 Capture 해도 할당이 늘지 않음
    public class RigSnapshot
    {
        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector3> velocities = new List<Vector3>();
        private readonly List<float> tensions = new List<float>();
        private readonly List<float> tensionPeaks = new List<float>();
        private readonly List<float> restLengths = new List<float>();
        private readonly List<float> holeLengths = new List<float>();
        private readonly List<float> submersions = new List<float>();
        private readonly List<bool> groundContacts = new List<bool>();
        private readonly List<float> wetRatios = new List<float>();
        private readonly List<float> waterHeights = new List<float>();
        private readonly List<float> groundHeights = new List<float>();
        private readonly List<float> sagTensions = new List<float>();
        private readonly List<Vector3> loads = new List<Vector3>();
        private readonly List<Vector3> pointPositions = new List<Vector3>();
        private readonly List<int> pointStarts = new List<int>();
        private readonly List<int> pointCounts = new List<int>();
        private readonly List<Vector3> hingedDirections = new List<Vector3>();
        private readonly List<float> hingedSubmersions = new List<float>();
        private float time;
        private bool hasReel;
        private float lineLength;
        private float releasedLength;
        private float retrievedLength;
        private bool hasRod;
        private float rodDeflection;
        private float rodForce;

        public IReadOnlyList<Vector3> Positions => positions;       // 노드 순서
        public IReadOnlyList<Vector3> Velocities => velocities;     // 노드 순서
        public IReadOnlyList<float> Tensions => tensions;           // 구간 순서, 스텝 평균 (N)
        public IReadOnlyList<float> TensionPeaks => tensionPeaks;   // 구간 순서, 스텝 최대 (N)
        public IReadOnlyList<float> RestLengths => restLengths;     // 구간 순서 (m)
        // 구간 순서, 구간 아래 끝에 있는 찌의 몸통 안 줄 길이 (m, 줄이 몸통을 지나는 찌가 아니면 0)
        public IReadOnlyList<float> HoleLengths => holeLengths;
        public IReadOnlyList<float> Submersions => submersions;     // 노드 순서, 몸체가 물에 잠긴 비율 (0 ~ 1)
        public IReadOnlyList<bool> GroundContacts => groundContacts; // 노드 순서, 지면에 닿아 있음
        public IReadOnlyList<float> WetRatios => wetRatios;         // 구간 순서, 물에 닿은 줄 길이 비율 (0 ~ 1)
        public IReadOnlyList<float> WaterHeights => waterHeights;   // 노드 순서, 수면 높이 (m, 수면이 없으면 −무한대)
        public IReadOnlyList<float> GroundHeights => groundHeights; // 노드 순서, 지면 높이 (m, 지면이 없으면 −무한대)
        public IReadOnlyList<float> SagTensions => sagTensions;     // 구간 순서, 늘어진 줄이 양 끝을 당기는 힘 (N)
        public IReadOnlyList<Vector3> Loads => loads;               // 구간 순서, 줄 1m 에 걸리는 하중 (N/m)
        // 구간 안의 줄 점 위치 (구간 i 의 점은 PointPositions[PointStarts[i]] 부터 PointCounts[i] 개, 팁 쪽부터)
        public IReadOnlyList<Vector3> PointPositions => pointPositions;
        public IReadOnlyList<int> PointStarts => pointStarts;    // 구간 순서
        public IReadOnlyList<int> PointCounts => pointCounts;    // 구간 순서
        // 노드에 경첩으로 붙은 몸체 (찌): 축 방향 (꼬리 → 머리, 없으면 zero), 잠긴 비율 (없으면 0). 노드 순서
        public IReadOnlyList<Vector3> HingedDirections => hingedDirections;
        public IReadOnlyList<float> HingedSubmersions => hingedSubmersions;
        public float Time => time;
        // 릴 (없으면 HasReel false, 줄 길이는 구간 길이 합)
        public bool HasReel => hasReel;
        public float LineLength => lineLength;              // 풀린 줄 전체 길이 (m)
        public float ReleasedLength => releasedLength;      // 이 스텝에 풀린 길이 (m)
        public float RetrievedLength => retrievedLength;    // 이 스텝에 감은 길이 (m)
        public bool IsSlipping => releasedLength > 0f;
        // 로드 (없으면 HasRod false)
        public bool HasRod => hasRod;
        public float RodDeflection => rodDeflection;        // 팁 처짐 (m)
        public float RodForce => rodForce;                  // 휨 스프링 힘 (N)

        public void Capture(RigSimulation simulation)
        {
            positions.Clear();
            velocities.Clear();
            tensions.Clear();
            tensionPeaks.Clear();
            restLengths.Clear();
            holeLengths.Clear();
            submersions.Clear();
            groundContacts.Clear();
            wetRatios.Clear();
            waterHeights.Clear();
            groundHeights.Clear();
            sagTensions.Clear();
            loads.Clear();
            pointPositions.Clear();
            pointStarts.Clear();
            pointCounts.Clear();
            hingedDirections.Clear();
            hingedSubmersions.Clear();
            hasReel = false;
            lineLength = 0f;
            releasedLength = 0f;
            retrievedLength = 0f;
            hasRod = false;
            rodDeflection = 0f;
            rodForce = 0f;

            if (simulation == null)
                return;

            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                positions.Add(nodes[i].Position);
                velocities.Add(nodes[i].Velocity);
                submersions.Add(nodes[i].Submersion);
                groundContacts.Add(nodes[i].IsOnGround);
                waterHeights.Add(nodes[i].HasWater ? nodes[i].WaterHeight : float.NegativeInfinity);
                groundHeights.Add(nodes[i].HasGround ? nodes[i].GroundHeight : float.NegativeInfinity);
                RigHingedBody hinged = simulation.GetHingedBody(nodes[i]);
                hingedDirections.Add(hinged != null ? hinged.Direction : Vector3.zero);
                hingedSubmersions.Add(hinged != null ? hinged.Submersion : 0f);
            }

            var spans = simulation.Spans;
            for (int i = 0; i < spans.Count; i++)
            {
                tensions.Add(spans[i].Tension);
                tensionPeaks.Add(spans[i].TensionPeak);
                restLengths.Add(spans[i].RestLength);
                holeLengths.Add(spans[i].Lower.HoleLength);
                wetRatios.Add(spans[i].WetRatio);
                sagTensions.Add(spans[i].SagTension);
                loads.Add(spans[i].Load);

                var points = spans[i].Points;
                pointStarts.Add(pointPositions.Count);
                pointCounts.Add(points.Count);
                for (int k = 0; k < points.Count; k++)
                    pointPositions.Add(points[k].Position);
            }

            time = simulation.Time;
            lineLength = simulation.TotalLength;

            ReelModel reel = simulation.Reel;
            if (reel != null)
            {
                hasReel = true;
                releasedLength = reel.ReleasedLength;
                retrievedLength = reel.RetrievedLength;
            }

            RodModel rod = simulation.Rod;
            if (rod != null)
            {
                hasRod = true;
                rodDeflection = rod.Deflection;
                rodForce = rod.SpringForce;
            }
        }
    }
}
