[English](README.md) | **한국어**

# PhysicalMonitorSizeChanger

Windows 레지스트리에 등록된 디스플레이의 **EDID 물리적 크기(cm/mm)** 를 안전하게 변경하고 복구하는 **WinUI 3** 데스크톱 유틸리티입니다.

---

## 개발 동기

- **Galaxy Z Fold 8**에서 **Moonlight**로 Windows 원격 환경을 자주 사용하면서, Surface 같은 Windows 태블릿처럼 **터치 키보드가 화면 하단에 도킹되지 않는 점**이 매우 불편했습니다.
- 터치 키보드가 도킹되면 키보드가 표시될 때 사용 중인 창이 자동으로 위로 올라가는 등 터치 조작 편의성이 크게 높아집니다.
- 하지만 Windows 터치 키보드는 디스플레이의 물리적 크기(EDID)를 읽어 **일정 크기(약 18인치) 이하일 때만 도킹 버튼을 활성화**하는 구조를 가지고 있습니다.
- Microsoft 문서를 찾아보던 중 레지스트리의 **EDID Override** 기능을 활용하면 OS가 인식하는 디스플레이 물리 크기를 바꿀 수 있겠다는 아이디어에서 출발했습니다.
- **C#을 공부하며 처음 만들어 본 프로젝트**이며, 개발 과정에서 부족하거나 미숙한 부분은 AI의 도움을 받아 보완하고 다듬었습니다.

---

## 이런 분께 추천합니다 (활용 방안)

- **Moonlight 등 원격 스트리밍 환경**에서 가상 디스플레이 크기를 태블릿 수준으로 맞춰, **Surface와 비슷한 Windows 태블릿 환경**처럼 사용하고 싶은 경우
- **Windows 오류나 모니터 EDID 인식 문제**로 터치 키보드 도킹 버튼이 사라졌을 때 강제로 다시 활성화하고 싶은 경우

---

## 사용 방법

1. `PhysicalMonitorSizeChanger.exe`를 실행합니다. *(관리자 권한 UAC 창이 뜨면 승인)*
2. 상단 **감지된 디스플레이** 목록에서 변경할 디스플레이를 선택합니다. *(목록이 갱신되지 않았다면 `새로고침` 클릭)*
3. 우측 카드에서 **프리셋**(`8"`, `11"`, `12"`, `13"`)을 누르거나 **사용자 지정**에서 원하는 대각선 인치(`5"~60"`)를 입력합니다.
4. 하단의 **「변경 후 현재 배율 유지」** 체크 여부를 확인합니다. *(기본 체크: EDID 변경 시 Windows가 화면 배율을 임의로 바꾸지 않도록 기존 배율을 유지)*
5. **적용하기** 버튼을 누르고 확인합니다. 화면이 잠시 깜빡인 뒤 디스플레이와 터치 키보드에 설정이 즉시 반영됩니다.
6. 원래 설정으로 돌아가고 싶을 때는 **되돌리기** 버튼을 누르면 최초 백업본(`EDID_BACKUP`)으로 원상 복구됩니다.

---

## 주요 기능

- **활성 디스플레이 자동 감지**: Win32 `EnumDisplayDevices`로 현재 활성화된 모니터와 레지스트리 EDID 정보를 조회합니다.
- **비율 유지 크기 역산**: 모니터의 실제 해상도 종횡비를 유지하면서 목표 인치(프리셋 `8"`, `11"`, `12"`, `13"` 또는 `5"~60"` 사용자 지정)에 해당하는 가로/세로(cm) 크기를 계산합니다.
- **EDID 패치 및 체크섬 자동 재계산**:
  - 기본 물리 크기(`Byte 21-22`, cm)와 Block 0 내 유효한 DTD(`DTD1~DTD4`, mm) 크기를 함께 갱신합니다.
  - `Byte 127` 체크섬을 다시 계산해 EDID 규격 무결성을 유지합니다.
- **원본 자동 백업 및 원상 복구**:
  - 최초 수정 시 `EDID_BACKUP`에 원본을 자동 보존하고, 이후 변경도 항상 원본을 기준으로 적용합니다.
  - 복구 시 커널 캐시까지 갱신되도록 원본 주입 → 장치 재시작 → `EDID_OVERRIDE` 제거 순서로 안전하게 되돌립니다.
- **변경 후 현재 배율 자동 유지 (옵션)**:
  - Windows CCD API(`QueryDisplayConfig` / `DisplayConfigSetDeviceInfo`)를 이용해 EDID 변경으로 권장 배율이 바뀌더라도 사용자가 설정한 배율(%)을 그대로 유지합니다.
- **즉시 반영**: `pnputil.exe /restart-device`로 대상 디스플레이 드라이버를 재시작하고 Windows 11 터치 키보드(`TextInputHost.exe`)를 갱신합니다.
- **다국어 지원**: 한국어(`ko-KR`), 영어(`en-US`) 자동 전환.

---

## 요구 사항

- **OS**: Windows 10 (버전 1809 / Build 17763) 이상 또는 Windows 11
- **권한**: 관리자 권한 필수 (실행 시 UAC 권한 상승 요청)
- **개발/빌드 환경**: .NET 10 SDK (`net10.0-windows10.0.26100.0`), Windows App SDK

---

## 빌드 및 테스트

```powershell
# 솔루션 빌드 (x64)
dotnet build PhysicalMonitorSizeChanger.slnx -p:Platform=x64

# 순수 단위 테스트 실행 (하드웨어 독립)
dotnet test Tests\Tests.csproj --filter "Category!=Hardware"

# 전체 테스트 실행 (로컬 디스플레이 연동 테스트 포함)
dotnet test Tests\Tests.csproj

# Release 단일 실행 파일(.exe) 배포 (x64 / ARM64)
dotnet publish PhysicalMonitorSizeChanger\PhysicalMonitorSizeChanger.csproj -c Release -p:Platform=x64 -p:PublishProfile=win-x64
dotnet publish PhysicalMonitorSizeChanger\PhysicalMonitorSizeChanger.csproj -c Release -p:Platform=ARM64 -p:PublishProfile=win-arm64
```

---

## 주의 사항 및 알려진 문제점

- **웹페이지가 확대되어 보일 수 있음**: OS가 인식하는 물리적 화면 크기가 작아지면서 일부 브라우저나 웹페이지가 확대되어 표시될 수 있습니다. 이 경우 브라우저의 확대/축소(Zoom) 비율을 수동으로 줄여서 사용해 주세요.
- 이 프로그램은 `HKLM\SYSTEM\CurrentControlSet\Enum\DISPLAY\...\Device Parameters` 레지스트리 값을 수정합니다.
- 적용·복구 중 디스플레이 드라이버 재시작으로 화면이 잠시 깜빡일 수 있습니다.
- CRU 등 다른 도구로 이미 `EDID_OVERRIDE`가 생성되어 있고 `EDID_BACKUP`이 없는 경우에는 안전을 위해 복구 작업이 중단됩니다.

---

## 라이선스

[Apache License 2.0](LICENSE.txt)
