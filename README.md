# 메아리 군단 (Encore of Shadows)

10초를 되감아 과거의 나와 함께 싸우는 3D 쿼터뷰 타임루프 액션 게임입니다.

![본체와 분신 넷이 함께 터뜨린 앙상블](Docs/Images/ensemble.jpg)

| 과거의 나와 함께 달리기 | 내려칠 자리를 알려 주는 바닥 예고 |
|---|---|
| ![본체와 분신 넷](Docs/Images/echoes.jpg) | ![적의 근접 공격 예고](Docs/Images/telegraph.jpg) |

- **엔진:** Unity 6000.3.29f1 (Unity 6.3 LTS), URP 17.3, Cinemachine 2.10.7, Input System 1.20.1
- **상태:** 핵심 전투와 타임루프, 주인공과 적 한 종, 무대 하나가 있는 플레이 가능한 연습장입니다. 역행 소리는 코드로 합성하고, 나머지 효과음과 음악, 메뉴는 아직 없습니다.

## 바로 실행하기

1. 모델과 이미지가 Git LFS에 있으므로 먼저 `git lfs install`을 한 번 실행하고 저장소를 받습니다.
2. Unity Hub에서 폴더를 추가하고 6000.3.29f1로 엽니다. 처음 열 때는 `Library`를 새로 만드느라 몇 분 걸립니다.
3. `Assets/_Project/Scenes/Sandbox.unity`를 열고 재생합니다.

| 동작 | 키보드와 마우스 | 게임패드 |
|---|---|---|
| 이동 | WASD | 왼쪽 스틱 |
| 베기 (3단 콤보) | 왼쪽 클릭 | X |
| 대시 | Space | A |
| 방어, 누른 직후는 패링 | 오른쪽 클릭 | LB |
| 시간 역행 | R | Y |

앙상블을 보려면 적을 몇 번 베고 R을 누른 뒤, 분신이 베는 순간에 같은 적을 함께 베면 됩니다. 적이 바닥에 초록 원을 깔면 안쪽이 다 차는 순간이 타격입니다. 그 직전에 방어를 누르면 패링이 나갑니다.

바닥이 곧 시계입니다. 긴 바늘은 지금 루프가 얼마나 흘렀는지, 짧은 바늘은 저장된 분신이 몇인지 보여 줍니다. 역행하면 바늘이 거꾸로 돕니다.

## 구조

```
Assets/_Project/
├── Scripts/
│   ├── Core/        시간 배속 관리, 풀, 물리 틱 보간
│   ├── Data/        ComboData (베기 수치)
│   ├── TimeLoop/    FrameSnapshot, GhostRecorder, TimeLoopManager, GhostPlayerReplayer
│   ├── Combat/      ShadowCombatController, AttackHitbox, EnsembleSystem, 적과 투사체
│   ├── Causality/   CausalityHealth, CausalityHealthSystem
│   ├── VFX_Juice/   LoopJuiceManager, 역행 화면 효과, 마법진과 연결선, 잔상, 검기, 바닥 시계
│   └── Editor/      에셋 가져오기 규칙, 프로젝트 설정, 연습장 씬 생성 메뉴
├── Shaders/         Ghost(분신), VFX(검기와 마법진, 바닥 예고, 윤곽광, 투사체), Environment(돌, 심연)
├── Art/             모델, 텍스처, 재질, 애니메이터
├── Prefabs/         P_Player, P_ShadowClone, P_SparringEnemy 등
└── Tests/PlayMode/  규칙 검증 테스트와 화면 캡처
SourceArt/           .blend, .sculta, 콘셉트 그림, 모델을 만든 Blender 스크립트
```

본체와 분신은 매 물리 틱마다 똑같은 `FrameSnapshot`을 내보냅니다. 히트박스와 체력은 이 스냅샷만 보므로, 과거에 벤 순간과 패링한 순간이 분신에게서 같은 틱에 되살아납니다. 물리를 다시 계산하지 않아 위치 오차가 쌓이지 않습니다.

씬과 프리팹은 메뉴 `Encore of Shadows > 2. Rebuild Sandbox Scene`으로 언제든 다시 만들 수 있습니다. 이 메뉴는 아래를 코드에 적힌 값으로 되돌리므로, 손으로 고친 것이 있으면 먼저 커밋해 둡니다.

- `Scenes/Sandbox.unity`, `Prefabs/`
- `Art/Materials`의 색과 수치, `Art/Animations`의 애니메이터
- `Settings/VP_NeonNoir.asset`(후처리), 품질 단계별 렌더 파이프라인, 제품명과 회사명

`Settings/ComboData_Shadow.asset`의 수치는 그대로 둡니다. 다만 베기의 시간이나 동작을 바꿨다면 이 메뉴를 다시 실행해야 검기가 칼을 따라갑니다.

## 설계에서 정한 것

명세에 없어서 직접 정한 규칙입니다. "고정"이라고 쓴 것 말고는 인스펙터에서 바꿀 수 있습니다.

| 규칙 | 기본값 | 위치 |
|---|---|---|
| 역행하면 본체도 루프 시작 위치로 돌아갑니다 | 켬 | `TimeLoopManager` |
| 역행할 때마다 기존 분신도 첫 틱부터 다시 재생합니다. 그래서 5인이 같은 순간에 모일 수 있습니다 | 고정 | `TimeLoopManager` |
| 재생이 끝난 분신은 3초 안에 역행하면 다시 불러옵니다 | 3초 | `TimeLoopManager` |
| 적의 위치와 체력은 되감지 않습니다 | 고정 | |
| 인과율 역풍만으로는 죽지 않고 체력 1을 남깁니다 | 끔 | `CausalityHealthSystem` |
| 앙상블 게이지가 가득 차면 다음 앙상블이 강해집니다 | 2배 | `EnsembleSystem` |
| 흑백 반전 깜빡임을 끄는 광과민성 보호 옵션이 있습니다 | 끔 | `LoopJuiceManager` |

## 테스트

Unity의 Test Runner에서 PlayMode 테스트를 실행합니다. 환경변수 `ENCORE_CAPTURE_DIR`에 폴더를 지정하면 주요 장면을 PNG로도 저장합니다. 환경변수는 Unity와 Unity Hub를 모두 닫은 상태에서 지정해야 적용됩니다.

## 에셋을 만든 방법

이 저장소의 그림과 모델에는 생성형 AI로 만든 것이 들어 있습니다. Steam에 낼 때는 콘텐츠 설문에 이 사실을 적어야 합니다.

| 에셋 | 만든 방법 |
|---|---|
| 주인공과 적의 콘셉트 그림 | Higgsfield (GPT Image 2.6) |
| 주인공과 적의 3D 원형, 뼈대, 동작 | Higgsfield (Meshy 7.1), 이후 Blender에서 줄이고 다듬고 타격 시점에 맞춰 다시 편집 |
| 돌과 청동 텍스처 | 노트북에서 돌린 FLUX.2 klein 4B |
| 검, 종, 화로, 톱니, 기둥 | Sculta 스크립트 (`SourceArt/Sculta`) |
| 무대, 시계판, 객석, 바위, 천 | Blender 스크립트 (`SourceArt/Scripts/kit.py`) |
| 셰이더, 마법진, 검기, 화면 효과, 역행 소리 | 코드로 작성 (검기의 길은 연습장 씬을 만들 때 베기 애니메이션에서 뜹니다) |
