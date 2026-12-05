# Elite Gomoku | 수업 과제용

Unity 6000.3.23f1 기반 15×15 렌주 오목입니다. 과제용 AI는 합법 칸을 선형 순회해 즉시 승리와 차단을 우선하고, 나머지는 한 수의 모양 점수로 비교합니다. 다수 탐색이나 강제승 증명은 사용하지 않습니다.

## 실행

1. Unity에서 Assets/Scenes/CourseGomoku.unity를 엽니다.
2. Play를 누르고 흑(선공) 또는 백(후공)을 고릅니다. 기본값은 흑이며, 백을 고르면 AI가 중앙 H8에 먼저 둡니다.
3. 새 대국에서 색을 다시 고를 수 있습니다. AI 대국을 끄면 로컬 2인 모드가 됩니다.

빌드 장면은 CourseGomoku 하나입니다. 제출용 코드는 Assets/CourseGomoku/Scripts, 검증은 Assets/CourseGomoku/Tests에 있습니다. 한글 폰트와 라이선스는 각각 Assets/UI/Fonts, Assets/StreamingAssets/ThirdPartyLicenses에 들어 있습니다.

## 기록

[개발 현황](Md/Development_Status.md)과 [AI 사용 기록](Md/Development_Records/AI_Usage_Log.md)의 과제용 항목을 참고합니다. 앞부분의 고급 AI 관련 절은 이전 개발 이력입니다.
