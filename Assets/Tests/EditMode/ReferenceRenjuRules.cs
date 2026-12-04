using System;
using System.Collections.Generic;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 전체 직선과 문자열을 사용하는 독립 저속 규칙 참조기
    /// </summary>
    internal static class ReferenceRenjuRules
    {
        // 네 방향의 좌표 변화
        private static readonly int[,] Directions = { { 1, 0 }, { 0, 1 }, { 1, 1 }, { 1, -1 } };

        // 테스트 보드의 가상 착수와 독립 판정
        internal static MoveVerdict Classify(byte[] cells, int index, Stone color)
        {
            // 입력 배열은 테스트 호출자의 별도 복사본
            cells[index] = (byte)color;

            try
            {
                bool overline = false;

                for (int direction = 0; direction < 4; direction++)
                {
                    List<int> line = Line(index, direction);
                    int length = Run(Text(cells, line), line.IndexOf(index), (char)('0' + (int)color));

                    if (length == 5 || (color == Stone.White && length >= 5))
                    {
                        return MoveVerdict.Win;
                    }

                    overline |= length >= 6;
                }

                if (color == Stone.White)
                {
                    return MoveVerdict.Legal;
                }

                if (overline)
                {
                    return MoveVerdict.ForbiddenOverline;
                }

                if (Fours(cells, index) >= 2)
                {
                    return MoveVerdict.ForbiddenDoubleFour;
                }

                return Threes(cells, index) >= 2 ? MoveVerdict.ForbiddenDoubleThree : MoveVerdict.Legal;
            }
            finally
            {
                // 재귀 중 예외에도 호출자 배열 복원
                cells[index] = 0;
            }
        }


        // 전체 직선의 길이 다섯 문자열에서 사 집계
        private static int Fours(byte[] cells, int anchor)
        {
            // 돌 좌표 문자열로 열린 사의 양쪽 완성점 병합
            var keys = new HashSet<string>();

            for (int direction = 0; direction < 4; direction++)
            {
                List<int> line = Line(anchor, direction);
                string text = Text(cells, line);

                for (int start = 0; start + 5 <= text.Length; start++)
                {
                    string window = text.Substring(start, 5);
                    int gap = window.IndexOf('0');

                    if (gap < 0 || window.Replace("1", "").Length != 1 ||
                        line.IndexOf(anchor) < start || line.IndexOf(anchor) >= start + 5)
                    {
                        continue;
                    }

                    char[] completion = text.ToCharArray();
                    completion[start + gap] = '1';

                    if (Run(new string(completion), start + gap, '1') != 5)
                    {
                        continue;
                    }

                    var stones = new List<int>();

                    for (int offset = 0; offset < 5; offset++)
                    {
                        if (offset != gap)
                        {
                            stones.Add(line[start + offset]);
                        }
                    }

                    stones.Sort();
                    keys.Add(direction + ":" + string.Join(",", stones));
                }
            }

            return keys.Count;
        }


        // 직선의 모든 빈 연장을 시도하여 진짜 삼 집계
        private static int Threes(byte[] cells, int anchor)
        {
            // 참조기는 후보 LUT 없이 전체 직선 연장 스캔
            var keys = new HashSet<string>();

            for (int direction = 0; direction < 4; direction++)
            {
                List<int> line = Line(anchor, direction);

                for (int candidate = 0; candidate < line.Count; candidate++)
                {
                    int extension = line[candidate];

                    if (cells[extension] != 0)
                    {
                        continue;
                    }

                    cells[extension] = 1;
                    var possibleKeys = new List<string>();

                    try
                    {
                        string text = Text(cells, line);

                        for (int start = 1; start + 4 < line.Count; start++)
                        {
                            if (text.Substring(start - 1, 6) != "011110" ||
                                candidate < start || candidate >= start + 4 ||
                                line.IndexOf(anchor) < start || line.IndexOf(anchor) >= start + 4)
                            {
                                continue;
                            }

                            char[] left = text.ToCharArray();
                            char[] right = text.ToCharArray();
                            left[start - 1] = '1';
                            right[start + 4] = '1';

                            if (Run(new string(left), start - 1, '1') != 5 || Run(new string(right), start + 4, '1') != 5)
                            {
                                continue;
                            }

                            var stones = new List<int>();

                            for (int offset = 0; offset < 4; offset++)
                            {
                                if (line[start + offset] != extension)
                                {
                                    stones.Add(line[start + offset]);
                                }
                            }

                            stones.Sort();
                            possibleKeys.Add(direction + ":" + string.Join(",", stones));
                        }
                    }
                    finally
                    {
                        cells[extension] = 0;
                    }

                    if (possibleKeys.Count > 0 && Classify(cells, extension, Stone.Black) == MoveVerdict.Legal)
                    {
                        keys.UnionWith(possibleKeys);
                    }
                }
            }

            return keys.Count;
        }


        // 보드 양 끝을 잇는 독립 직선 좌표열 생성
        private static List<int> Line(int anchor, int direction)
        {
            // 시작점을 보드 끝으로 옮긴 뒤 직선 열거
            int x = anchor % 15;
            int y = anchor / 15;
            int dx = Directions[direction, 0];
            int dy = Directions[direction, 1];

            while (x - dx >= 0 && x - dx < 15 && y - dy >= 0 && y - dy < 15)
            {
                x -= dx;
                y -= dy;
            }

            var result = new List<int>();

            while (x >= 0 && x < 15 && y >= 0 && y < 15)
            {
                result.Add(y * 15 + x);
                x += dx;
                y += dy;
            }

            return result;
        }


        // 독립 직선의 문자열 변환
        private static string Text(byte[] cells, List<int> line)
        {
            // 배열 인덱스 기반 본 구현과 판정 경로 분리
            var chars = new char[line.Count];

            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = (char)('0' + cells[line[i]]);
            }

            return new string(chars);
        }


        // 문자열의 양쪽 연속 길이 집계
        private static int Run(string text, int center, char stone)
        {
            // 다섯 개 이후에도 최대 연속 길이 확인
            int left = center;
            int right = center;

            while (left > 0 && text[left - 1] == stone)
            {
                left--;
            }

            while (right + 1 < text.Length && text[right + 1] == stone)
            {
                right++;
            }

            return right - left + 1;
        }
    }
}
