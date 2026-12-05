namespace EliteGomoku
{
    /// <summary>
    /// 검색 호출 하나의 Killer 및 색상별 History와 조용한 후보 분류 보관
    /// </summary>
    internal sealed class SearchHeuristics
    {
        // 호출별 고정 배열과 사용 진단
        private const int HistoryLimit = 32767;
        private readonly int[,] killers = new int[GomokuAI.MaxDepth + 1, 2];
        private readonly int[,] history = new int[2, GomokuBoard.CellCount];
        private readonly uint[,] quiet = new uint[GomokuAI.MaxDepth + 1, GomokuBoard.CellCount];
        private readonly uint[] generations = new uint[GomokuAI.MaxDepth + 1];
        internal long KillerUses { get; private set; }
        internal long HistoryUses { get; private set; }
        internal long Updates { get; private set; }
        internal long OrderedCandidates { get; private set; }
        internal long QuietCandidates { get; private set; }
        internal long Promotions { get; private set; }

        // 호출 시작 시 두 Killer 슬롯의 빈 좌표 초기화
        internal SearchHeuristics()
        {
            for (int ply = 0; ply <= GomokuAI.MaxDepth; ply++)
            {
                killers[ply, 0] = -1;
                killers[ply, 1] = -1;
            }
        }


        // 기존 전술 정렬 점수를 좌표별 세대 번호로 보관
        internal void CaptureQuiet(int ply, int[] moves, int[] scores, int count, int threshold)
        {
            // 세대 번호로 이전 형제 분류 무효화하며 넘칠 때 해당 행만 초기화
            uint generation = unchecked(generations[ply] + 1);

            if (generation == 0)
            {
                for (int move = 0; move < GomokuBoard.CellCount; move++)
                {
                    quiet[ply, move] = 0;
                }

                generation = 1;
            }

            generations[ply] = generation;

            for (int i = 0; i < count; i++)
            {
                quiet[ply, moves[i]] = scores[i] < threshold ? generation : 0;
            }
        }


        // 전술 및 승인 힌트 슬롯을 고정한 안정 삽입 정렬
        internal void Order(int ply, Stone color, int[] moves, int count, int ttHint, int rootHint)
        {
            OrderedCandidates += count;

            // 힌트도 조용한 컷오프 기록에서는 원래 전술 분류 유지
            for (int i = 0; i < count; i++)
            {
                int move = moves[i];

                if (!CanOrder(ply, move, ttHint, rootHint))
                {
                    continue;
                }

                QuietCandidates++;
                int rank = Rank(ply, move);
                KillerUses += rank > 0 ? 1 : 0;
                HistoryUses += history[(int)color - 1, move] > 0 ? 1 : 0;
                int slot = i;

                // 보호된 슬롯을 건너뛰며 조용한 슬롯끼리만 이동
                for (int previous = i - 1; previous >= 0; previous--)
                {
                    int other = moves[previous];

                    if (!CanOrder(ply, other, ttHint, rootHint))
                    {
                        continue;
                    }

                    int otherRank = Rank(ply, other);

                    if (otherRank > rank || (otherRank == rank &&
                        history[(int)color - 1, other] >= history[(int)color - 1, move]))
                    {
                        break;
                    }

                    moves[slot] = other;
                    slot = previous;
                }

                if (slot != i)
                {
                    Promotions++;
                }

                moves[slot] = move;
            }
        }


        // 정상 beta 컷오프의 조용한 수만 최신 Killer와 포화 History에 반영
        internal void Record(int ply, Stone color, int move, int depth)
        {
            if (!IsQuiet(ply, move))
            {
                return;
            }

            if (killers[ply, 0] != move)
            {
                killers[ply, 1] = killers[ply, 0];
                killers[ply, 0] = move;
            }

            int side = (int)color - 1;
            history[side, move] = System.Math.Min(HistoryLimit, history[side, move] + depth * depth);
            Updates++;
        }


        // 전술 및 힌트를 제외한 정렬 가능 좌표 확인
        private bool CanOrder(int ply, int move, int ttHint, int rootHint)
        {
            return IsQuiet(ply, move) && move != ttHint && move != rootHint;
        }


        // 해당 ply의 마지막 후보 준비에서 등록된 조용한 수만 인정
        private bool IsQuiet(int ply, int move)
        {
            return generations[ply] != 0 && quiet[ply, move] == generations[ply];
        }


        // 두 Killer의 우선순위 조회
        private int Rank(int ply, int move)
        {
            return killers[ply, 0] == move ? 2 : killers[ply, 1] == move ? 1 : 0;
        }
    }
}
