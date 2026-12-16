---
name: comment-review
description: 코드 주석 점검·정리 — 틀린 cref, 날짜·계획 번호, 메카 전환 잔재, 이미 생긴 것을 "나중에/아직"이라 말하는 주석, 주석 처리된 코드를 찾아 고친다. 사용자가 주석 검토·정리를 청하거나 /comment-review 를 칠 때.
---

# 주석 점검

기본 범위는 **지난 점검 이후 바뀐 .cs**. 사용자가 "전부"라고 하면 `--all`.

## 순서

1. 후보 뽑기 — `python .claude/skills/comment-review/scan.py` (`--all` / `--since <ref>` / `--no-build`)
   - XML 주석 경고(CS1570 형식, CS1574 cref, CS1734 paramref)는 `dotnet build`에 `GenerateDocumentationFile`을 켜서 잡는다. 주석 안 이름이 코드에서 사라지면 여기서 걸린다
2. 갈래별로 판단해 고친다
   | 갈래 | 처리 |
   |---|---|
   | XML 주석 | 고친다. `<->` 같은 꺾쇠는 `↔`로, 없는 멤버는 지금 이름으로 |
   | 날짜 | `python .claude/skills/comment-review/strip_dates.py <파일...>` (`--dry`로 먼저 본다). "함정"→`INCIDENTS`, "규칙"→`CONVENTIONS`로 바꿔 남긴다 |
   | 계획 번호 | `M7`→저장, `M8`→멀티, `M6`/`M2`→맵(생성), `단계 N`→그 주제어(PLAN에서 확인). `docs/MILESTONE.md M1`처럼 **문서 절을 가리키는 것은 둔다** |
   | 전환 잔재 | 핫바·재장전·탄창·소모품·정조준·투척·근접·방어구. **코드에 그 기능이 남아 있으면 주석은 맞다** — 그때는 죽은 코드 후보로 보고만 한다. "재장전이 없다 → 열이 메운다", 폐기 enum 자리처럼 **왜**를 말하는 것은 둔다 |
   | 경과 서술 | "예전에는/…를 대체했다/바꿨다"는 지금 상태로 줄인다. id·enum 값을 비워 둔 이유는 둔다(RULES 식별자) |
   | 미래 약속 | "(다음)·생기면·나중에·아직·임시" — **그것이 이미 생겼는지 Grep으로 확인**하고, 생겼으면 지금 말로 |
   | 주석 처리된 코드 | 지운다 |
3. 후보 밖도 본다 — 이번 범위에서 **바뀐 코드 바로 위 주석**이 바뀐 동작과 맞는지. 스캔이 못 잡는 드리프트는 대개 여기
4. 빌드 확인 — `dotnet build Assembly-CSharp.csproj -v:q -nologo -clp:ErrorsOnly` (에디터 어셈블리도)
5. 기준 적기 — `python .claude/skills/comment-review/scan.py --mark`

## 고치는 기준 (CONVENTIONS "주석")

- 한국어, 무엇이 아니라 **왜**. Claude용 메모체 — 다듬는 데 비용 쓰지 않는다
- 지금 상태만. 날짜·경과 없음
- 계획 번호 대신 주제어
- 코드 동작은 바꾸지 않는다. 죽은 코드·이름 문제는 **보고만**

## 편집

- 여러 파일 같은 치환은 Python으로(BOM·줄끝 유지: `rb`로 읽고 `utf-8-sig` 여부를 보고 `newline=""`로 쓴다). 한 줄 치환은 `sed -i`
- 백슬래시가 든 수정은 Edit 도구로(CLAUDE.md)

## 보고

바꾼 갈래별 개수 + 보고만 한 것(죽은 코드 후보, 판단이 필요한 것). 과정은 쓰지 않는다.
