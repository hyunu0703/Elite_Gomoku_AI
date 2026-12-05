using System;
using System.Runtime.InteropServices;

namespace EliteGomoku
{
    internal enum BoundType : byte { Exact, Lower, Upper }

    /// <summary>
    /// 호출 전용 고정 슬롯 전이표와 문맥 및 메이트 거리 변환
    /// </summary>
    internal sealed class TranspositionTable
    {
        // 고정 용량과 실제 저장 배열
        internal const int DefaultCapacity = 1 << 19;
        private readonly Entry[] entries;
        internal int Capacity => entries.Length;
        internal long MemoryBytes => MemoryMarshal.AsBytes(new ReadOnlySpan<Entry>(entries)).Length;

        // 호출 내부 진단과 완료 저장 횟수
        internal long Probes { get; private set; }
        internal long Hits { get; private set; }
        internal long ScoreCutoffs { get; private set; }
        internal long Hints { get; private set; }
        internal long Stores { get; private set; }

        // 기본 또는 테스트 전용 작은 2의 거듭제곱 배열 생성
        internal TranspositionTable(int capacity = DefaultCapacity)
        {
            // 비트 마스크 인덱싱의 전제 검증
            if (capacity < 1 || (capacity & (capacity - 1)) != 0)
            {
                throw new ArgumentException("Capacity must be a positive power of two");
            }

            entries = new Entry[capacity];
        }


        // 고정 정책 ID와 현재 후보 및 정렬 문맥 구성
        internal static ulong Context(CandidatePolicy policy, bool isRoot, MoveOrdering ordering)
        {
            // 규칙 오프닝 0..7 평가 8..15 후보 버전 16..23 정책 24 루트 25 정렬 26
            // 거리 27..28 상한 29..36 확장 정책 37..40 확장 예산 41..48
            int radius = policy == CandidatePolicy.Selective ? 2 : 0;
            int limit = policy == CandidatePolicy.Selective ? (isRoot ? GomokuAI.RootLimit : GomokuAI.InnerLimit) : 0;
            return 1UL | (1UL << 8) | (1UL << 16) | ((ulong)policy << 24) |
                (isRoot ? 1UL << 25 : 0UL) | ((ulong)ordering << 26) |
                ((ulong)radius << 27) | ((ulong)limit << 29);
        }


        // 전체 키와 모든 정책 문맥이 일치하는 항목만 조회
        internal bool TryGet(ulong key, ulong context, out Entry entry)
        {
            // 키 0과 빈 슬롯을 Occupied로 구분
            Probes++;
            entry = entries[(int)(key & (ulong)(entries.Length - 1))];

            if (!entry.Occupied || entry.Key != key || entry.Context != context)
            {
                entry = default;
                return false;
            }

            Hits++;
            return true;
        }


        // 동일 남은 깊이의 증명된 점수만 기존 창에 적용
        internal bool TryScore(Entry entry, int depth, int ply, int alpha, int beta, out int score)
        {
            // 호환 문맥 조회 이후에만 호출하며 검색 창은 변경하지 않는 정책
            score = FromStoredScore(entry.Score, ply);
            bool canUse = entry.Occupied && entry.Depth == depth &&
                (entry.Bound == BoundType.Exact || (entry.Bound == BoundType.Lower && score >= beta) ||
                (entry.Bound == BoundType.Upper && score <= alpha));

            if (canUse)
            {
                ScoreCutoffs++;
            }

            return canUse;
        }


        // 확정 후보 안의 힌트만 나머지 상대 순서를 유지하며 앞으로 이동
        internal void ApplyHint(int[] moves, int count, int bestMove)
        {
            // 합법성 검증과 후보 확정 및 전술 정렬 이후에만 적용
            int slot = Array.IndexOf(moves, bestMove, 0, count);

            if (slot <= 0)
            {
                return;
            }

            Array.Copy(moves, 0, moves, 1, slot);
            moves[0] = bestMove;
            Hints++;
        }


        // 완료 노드의 깊이와 Exact 우선순위로 교체
        internal void Store(ulong key, ulong context, int depth, int score, int bestMove, BoundType bound, int ply)
        {
            // 센티널과 일반 평가를 메이트 값으로 오인하지 않는 저장 경계
            if (score <= -PositionEvaluator.Infinity || score >= PositionEvaluator.Infinity)
            {
                return;
            }

            int slot = (int)(key & (ulong)(entries.Length - 1));
            Entry previous = entries[slot];

            if (previous.Occupied && (previous.Depth > depth ||
                (previous.Depth == depth && previous.Bound == BoundType.Exact && bound != BoundType.Exact)))
            {
                return;
            }

            entries[slot] = new Entry
            {
                Key = key, Context = context, Depth = depth, Score = ToStoredScore(score, ply),
                BestMove = bestMove, Bound = bound, Occupied = true
            };
            Stores++;
        }


        // 루트 거리가 포함된 실제 메이트만 국면 기준 거리로 정규화
        internal static int ToStoredScore(int score, int ply)
        {
            // 깊이 경계의 한 수 앞 승리까지 포함한 대칭 메이트 구간
            int threshold = PositionEvaluator.Mate - (GomokuAI.MaxDepth + 1);
            return score >= threshold && score <= PositionEvaluator.Mate ? score + ply
                : score <= -threshold && score >= -PositionEvaluator.Mate ? score - ply : score;
        }


        // 저장된 국면 기준 메이트를 현재 루트 거리로 환산
        internal static int FromStoredScore(int score, int ply)
        {
            // 저장 시 더한 최대 ply까지 허용하고 센티널은 구간에서 제외
            int threshold = PositionEvaluator.Mate - (GomokuAI.MaxDepth + 1);
            int maximum = PositionEvaluator.Mate + GomokuAI.MaxDepth;
            return score >= threshold && score <= maximum ? score - ply
                : score <= -threshold && score >= -maximum ? score + ply : score;
        }


        /// <summary>
        /// 전체 키와 정책 및 완료 노드의 점수 경계 보관
        /// </summary>
        internal struct Entry
        {
            // 고정 배열에 보관하는 값 자료만 포함
            internal ulong Key;
            internal ulong Context;
            internal int Depth;
            internal int Score;
            internal int BestMove;
            internal BoundType Bound;
            internal bool Occupied;
        }
    }
}
