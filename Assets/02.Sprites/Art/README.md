# 아트 슬롯

보통은 이 폴더를 쓰지 않는다 — 들여와 설정을 맞춘 스프라이트를 유니티 창 `Tools/Art Slots`의 그 줄 스프라이트 칸에 끌어 놓으면 참조만 이어진다(복사 없음).
이 폴더는 대체 길(PixelLab 출력용): `<슬롯 이름>.png`로 두면 들여오기 설정(Sprite·Point·무압축·밉맵 끔·PPU 16)이 자동으로 맞고, 슬롯 칸이 비어 있을 때만 `Resources/ArtSlotTable`에 이어진다.
슬롯 이름·쓰는 곳·필요 크기는 `Tools/Art Slots`(원본 `Assets/08.SO/Editor/ArtSlotCatalog.asset`).
