# 원본 작업 파일

Unity가 읽지 않는 원본입니다. 게임을 실행하는 데는 필요하지 않습니다.

| 폴더 | 내용 |
|---|---|
| `Characters/` | 뼈대와 동작이 들어 있는 주인공과 적. 텍스처는 `Assets/_Project/Art/Textures`를 가리킵니다 |
| `Stage/` | 무대 부품 34개를 모아 둔 `theatre_kit.blend` |
| `Sculta/` | 검, 청동 소품, 기둥, 아치를 만든 Sculta 스크립트 |
| `Concept/` | 주인공과 적의 정면, 옆면, 뒷면 콘셉트 그림 (AI 생성). `_mask`는 적의 초록 균열만 남긴 그림입니다 |
| `Scripts/` | Blender 5.2용 스크립트. 사용법은 각 파일 맨 위에 있습니다 |

## 무대 부품 고치기

1. `Stage/theatre_kit.blend`를 열어 고치고 저장합니다. 재질 슬롯 이름(`M_stone`, `M_bronze` 등)은 그대로 둡니다. Unity가 이 이름으로 재질을 연결합니다.
2. 저장소 폴더에서 아래처럼 고친 부품만 내보냅니다. Blender의 기본 내보내기 설정을 쓰면 Unity에서 부품이 눕거나 크기가 100배가 됩니다.

```
blender -b SourceArt/Stage/theatre_kit.blend -P SourceArt/Scripts/export_part.py -- Assets/_Project/Art/Models SM_Brazier
```

캐릭터를 손으로 내보낼 때는 `Scripts/build_character.py` 끝의 내보내기 설정을 그대로 씁니다.
