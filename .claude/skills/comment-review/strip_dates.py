"""코드 주석에서 날짜 표기를 걷어낸다. 주석 부분(// 뒤)만 건드린다.

사용: python strip_dates.py <파일...>   (--dry 면 바뀔 줄만 찍는다)
"""
import re
import sys

DATE = r"\d{4}-\d{2}-\d{2}(?: → \d{2}-\d{2} 정리)?"

# 순서대로. 날짜에 붙은 꼬리말이 문서를 가리키면 문서 이름으로 바꾼다.
RULES = [
    (re.compile(rf"\(\s*{DATE} 규칙, {DATE} 고침\s*\)"), "(CONVENTIONS)"),
    (re.compile(rf"{DATE} 함정"), "INCIDENTS"),
    (re.compile(rf"{DATE} (?:표기 )?규칙"), "CONVENTIONS"),
    (re.compile(rf"{DATE} (?:결정|공통화)"), ""),
    (re.compile(rf"{DATE}\s*(?:—\s*)?"), ""),
]
CLEAN = [
    (re.compile(r"\(\s*[,—]\s*"), "("),
    (re.compile(r"\s*[,—]\s*\)"), ")"),
    (re.compile(r"\s*\(\s*\)"), ""),
    (re.compile(r"\s+—\s*([.。])"), r"\1"),
    (re.compile(r"\s+—\s*$"), ""),
]


def fix_comment(text):
    for rx, rep in RULES + CLEAN:
        text = rx.sub(rep, text)
    return text


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    dry = "--dry" in sys.argv
    for path in [a for a in sys.argv[1:] if a != "--dry"]:
        with open(path, "rb") as f:
            data = f.read()
        bom = data.startswith(b"\xef\xbb\xbf")
        raw = data.decode("utf-8-sig")
        lines = raw.split("\n")
        changed = False
        for i, line in enumerate(lines):
            idx = line.find("//")
            if idx < 0 or not re.search(DATE, line[idx:]):
                continue
            new = line[:idx] + fix_comment(line[idx:])
            if new != line:
                changed = True
                print(f"{path}:{i + 1}\n  - {line.strip()}\n  + {new.strip()}")
                lines[i] = new
        if changed and not dry:
            with open(path, "w", encoding="utf-8-sig" if bom else "utf-8", newline="") as f:
                f.write("\n".join(lines))


if __name__ == "__main__":
    main()
