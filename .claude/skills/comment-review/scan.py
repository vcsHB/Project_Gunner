"""주석 점검 후보를 찍는다. 고치지는 않는다 — 판단은 사람(Claude)이.

사용:
  python .claude/skills/comment-review/scan.py            # 지난 점검 이후 바뀐 .cs (기준: .last-review 의 커밋)
  python .claude/skills/comment-review/scan.py --all      # Assets/01.Scripts 전부
  python .claude/skills/comment-review/scan.py --since <ref>
  python .claude/skills/comment-review/scan.py --mark     # 점검 끝 — 지금 HEAD를 기준으로 적는다
  --no-build                                              # XML 주석 검사(dotnet build) 건너뛰기
"""
import os
import re
import subprocess
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SCRIPTS = "Assets/01.Scripts"
MARK = os.path.join(os.path.dirname(__file__), ".last-review")

# (이름, 정규식, 설명). 주석 부분(// 뒤)에만 건다.
CHECKS = [
    ("날짜", r"\d{4}-\d{2}-\d{2}", "지운다 — strip_dates.py"),
    ("계획 번호", r"(?<![A-Za-z0-9_])M\d(?![0-9A-Za-z_])|단계 \d", "주제어로. 'MILESTONE M1'처럼 문서 절을 가리키면 둔다"),
    ("전환 잔재", r"핫바|재장전|탄창|소모품|정조준|투척|안전핀|방어구|헬멧|배낭|근접 무기|[Hh]otbar|[Rr]eload|[Mm]agazine",
     "코드에 아직 있으면 둔다. 없는 것을 말하면 고친다"),
    ("경과 서술", r"예전|이전에는|대체했다|바꿨다|없앴다|였다\.|이었다", "지금 상태만 남긴다. id 재사용 금지 같은 '왜'는 둔다"),
    ("미래 약속", r"\(다음\)|생기면|생긴 뒤|나중에|아직|임시", "이미 생겼는지 코드로 확인"),
    ("주석 처리된 코드", r"^\s*//\s*(Debug\.|[A-Za-z_][\w.]*\s*\(.*\)\s*;|[A-Za-z_][\w.]*\s*=[^=].*;|if\s*\(|return\b)", "지운다"),
]
DOC_WARN = re.compile(r"(Assets[\\/]01\.Scripts[^(]+)\((\d+),\d+\): warning (CS1570|CS1574|CS1580|CS1584|CS1734|CS1572)[^\[]*")


def git(*args):
    return subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True, encoding="utf-8").stdout


def target_files(argv):
    if "--all" in argv:
        out = []
        for d, _, fs in os.walk(os.path.join(ROOT, SCRIPTS)):
            out += [os.path.relpath(os.path.join(d, f), ROOT).replace("\\", "/") for f in fs if f.endswith(".cs")]
        return sorted(out), "전부"
    if "--since" in argv:
        base = argv[argv.index("--since") + 1]
    elif os.path.exists(MARK):
        base = open(MARK, encoding="utf-8").read().strip()
    else:
        return target_files(["--all"])
    changed = set(git("diff", "--name-only", base, "--", SCRIPTS).split())
    changed |= set(git("ls-files", "--others", "--exclude-standard", "--", SCRIPTS).split())
    return sorted(f for f in changed if f.endswith(".cs") and os.path.exists(os.path.join(ROOT, f))), f"{base[:8]} 이후"


def comment_part(line):
    i = line.find("//")
    return None if i < 0 else line[i:]


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    argv = sys.argv[1:]
    if "--mark" in argv:
        head = git("rev-parse", "HEAD").strip()
        open(MARK, "w", encoding="utf-8").write(head + "\n")
        print(f"기준을 {head[:8]}로 적었다.")
        return

    files, scope = target_files(argv)
    print(f"# 범위: {scope} — 파일 {len(files)}개\n")
    if not files:
        return
    fileset = set(files)

    if "--no-build" not in argv:
        print("## XML 주석 (cref·paramref·형식)")
        seen = set()
        for proj in ("Assembly-CSharp.csproj", "Assembly-CSharp-Editor.csproj"):
            r = subprocess.run(["dotnet", "build", proj, "-v:q", "-nologo", "-p:GenerateDocumentationFile=true"],
                               cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
            for m in DOC_WARN.finditer(r.stdout):
                path = m.group(1).replace("\\", "/")
                key = (path, m.group(2), m.group(3))
                if path in fileset and key not in seen:
                    seen.add(key)
                    print(f"- {path}:{m.group(2)} {m.group(3)} {m.group(0).split(': ', 2)[-1].strip()[:120]}")
        print("(새 파일은 유니티가 csproj를 갱신하기 전까지 빠진다)\n")

    rx = [(n, re.compile(p), why) for n, p, why in CHECKS]
    hits = {n: [] for n, _, _ in CHECKS}
    for f in files:
        with open(os.path.join(ROOT, f), encoding="utf-8-sig", errors="replace") as fh:
            for no, line in enumerate(fh, 1):
                c = comment_part(line)
                if c is None:
                    continue
                for n, r, _ in rx:
                    target = line if n == "주석 처리된 코드" else c
                    if r.search(target):
                        hits[n].append(f"{f}:{no}: {c.strip()[:160]}")
    for n, _, why in CHECKS:
        print(f"## {n} ({len(hits[n])}) — {why}")
        for h in hits[n][:80]:
            print("- " + h)
        if len(hits[n]) > 80:
            print(f"- … {len(hits[n]) - 80}개 더")
        print()


if __name__ == "__main__":
    main()
