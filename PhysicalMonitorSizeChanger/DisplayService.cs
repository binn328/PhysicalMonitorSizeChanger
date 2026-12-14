using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace PhysicalMonitorSizeChanger;

/// <summary>
/// 디스플레이 정보 레코드
/// </summary>
/// <param name="Name"></param>
/// <param name="InstanceId"></param>
/// <param name="HardwareId"></param>
/// <param name="RegistryAddress"></param>
/// <param name="Inches"></param>
/// <param name="WidthCm"></param>
/// <param name="HeightCm"></param>
/// <param name="WidthPx"></param>
/// <param name="HeightPx"></param>
/// <param name="RatioString"></param>
/// <param name="IsOverridden"></param>
public sealed record DisplayInfo(
    string RegistryAddress,
    string InstanceId,
    string Name,
    string HardwareId,
    double Inches,
    int WidthCm,
    int HeightCm,
    int WidthPx,
    int HeightPx,
    string RatioString,
    bool IsOverridden
);

/// <summary>
/// 목표 인치 수를 만들기 위한 가로 세로 cm 레코드
/// </summary>
/// <param name="WidthCm"></param>
/// <param name="HeightCm"></param>
/// <param name="Inches"></param>
public sealed record TargetSize(
    int WidthCm,
    int HeightCm,
    double Inches
);

/// <summary>
/// 작업 결과 Enum
/// </summary>
public enum DisplayOperationStatus
{
    Success,
    RebootRequired,
    AccessDenied,
    DisplayNotFound,
    InvalidEdid,
    BackupNotFound,
    RestartFailed,
    UnknownError
}

/// <summary>
/// 작업 결과 정보
/// </summary>
/// <param name="Status"></param>
/// <param name="Detail"></param>
public sealed record DisplayOperationResult(
    DisplayOperationStatus Status,
    string? Detail = null)
{
    public bool IsSuccess => Status is DisplayOperationStatus.Success
                                    or DisplayOperationStatus.RebootRequired;
}

public class DisplayService
{
    // 레지스트리 경로 상수
    private const string EnumDisplayRoot = @"SYSTEM\CurrentControlSet\Enum\DISPLAY";

    /// <summary>
    /// 활성화된 어댑터에 연결된 디스플레이 인스턴스 ID 리스트로 반환한다.
    /// </summary>
    /// <returns>디스플레이 인스턴스 ID 리스트</returns>
    public static List<string> GetDisplayInstanceIds()
    {
        List<string> list = new();

        // 디스플레이 어댑터 조회 준비
        var adapter = new DISPLAY_DEVICEW
        {
            cb = (uint)Marshal.SizeOf<DISPLAY_DEVICEW>()
        };

        // 모든 디스플레이 어댑터 조회
        for (uint i = 0; PInvoke.EnumDisplayDevices(null, i, ref adapter, 0); i++)
        {
            // 비활성 어댑터면 넘김
            if (!adapter.StateFlags.HasFlag(DISPLAY_DEVICE_STATE_FLAGS.DISPLAY_DEVICE_ACTIVE)) continue;

            string adapterName = adapter.DeviceName.ToString();

            var monitor = new DISPLAY_DEVICEW
            {
                cb = (uint)Marshal.SizeOf<DISPLAY_DEVICEW>()
            };

            // 활성 어댑터에 연결된 모니터 조회
            for (uint j = 0; PInvoke.EnumDisplayDevices(adapterName, j, ref monitor, PInvoke.EDD_GET_DEVICE_INTERFACE_NAME); j++)
            {
                // 비활성 모니터면 넘김
                if (!monitor.StateFlags.HasFlag(DISPLAY_DEVICE_STATE_FLAGS.DISPLAY_DEVICE_ACTIVE)) continue;

                string monitorId = monitor.DeviceID.ToString();

                string[] parts = monitorId.Split("#");

                // 길이 3 미만이면 필요한 정보 없음. 넘김.
                if (parts.Length < 3) continue;

                string registryAddress = $@"{parts[1]}\{parts[2]}";
                if (!list.Contains(registryAddress))
                {
                    list.Add(registryAddress);
                }
            }
        }
        return list;
    }

    /// <summary>
    /// 디스플레이 인스턴스 ID를 받아 EDID를 조회해 디스플레이 정보 레코드를 반환한다.
    /// </summary>
    /// <param name="displayInstanceId"></param>
    /// <returns>디스플레이 정보 레코드</returns>
    public static DisplayInfo? GetDisplayInfo(string displayInstanceId)
    {
        /* 1. RegistryAddress 만들기 */
        string registryAddress = $@"{EnumDisplayRoot}\{displayInstanceId}";
        try
        {
            /* 디스플레이 레지스트리 키를 가져옴 */
            using var displayKey = Registry.LocalMachine.OpenSubKey(registryAddress);
            if (displayKey is null) return null;

            /* 2. Name 가져오기 */
            string rawName = displayKey.GetValue("FriendlyName")?.ToString()
                ?? displayKey.GetValue("DeviceDesc")?.ToString()
                ?? "";
            string name = ParseDisplayName(rawName);

            /* 3. HardwareId 가져오기 */
            string[] partsDisplayInstanceId = displayInstanceId.Split(@"\");
            if (partsDisplayInstanceId.Length < 2) return null;

            string hardwareId = partsDisplayInstanceId[0];

            /* 4. EDID 정보 분석 */
            using var edidKey = displayKey.OpenSubKey("Device Parameters");
            if (edidKey is null) return null;

            byte[]? edid = null;
            bool isOverridden = false;

            /* 4-1. 덮어쓴 정보가 있는지 확인 */
            {
                using var overrideKey = edidKey.OpenSubKey("EDID_OVERRIDE");
                if (overrideKey?.GetValue("0") is byte[] overriddenEdid && overriddenEdid.Length >= 128)
                {
                    edid = overriddenEdid;
                    isOverridden = true;

                }
            }
            /* 4-2. 덮어쓴 정보가 없으면 원본을 가져옴 */
            if (edid is null && edidKey.GetValue("EDID") is byte[] rawEdid && rawEdid.Length >= 128)
            {
                edid = rawEdid;
            }

            /* 4-3. EDID 정보가 없거나 byte 길이가 23 미만이면 실패 */
            if (edid is null || edid.Length < 23) return null;

            /* 5. EDID DTD1~DTD4 블럭에서 모니터 고유 해상도 추출 (실패 시 현재 활성 해상도 폴백) */
            (int widthPx, int heightPx) = ExtractNativeResolution(edid);
            if ((widthPx <= 0 || heightPx <= 0) && TryGetCurrentResolution(displayInstanceId, out int activeW, out int activeH))
            {
                widthPx = activeW;
                heightPx = activeH;
            }

            /* 6. 모니터 cm 가로 세로 길이 추출 (EDID 1.4 종횡비 인코딩 방어 포함) */
            (int widthCm, int heightCm) = ExtractPhysicalSizeCm(edid);

            /* 7. 대각선 인치(1" = 2.54cm) 계산 => sqrt(w^2 + h^2) / 2.54 */
            double inches = (widthCm > 0 && heightCm > 0)
                ? Math.Round(Math.Sqrt(widthCm * widthCm + heightCm * heightCm) / 2.54, 1)
                : 0.0;

            /* 8. UI에 사용될 비율 문자열 */
            string ratioString = GetRatioString(widthPx, heightPx);

            return new DisplayInfo(
                registryAddress,
                displayInstanceId,
                name,
                hardwareId,
                inches,
                widthCm,
                heightCm,
                widthPx,
                heightPx,
                ratioString,
                isOverridden);
        }
        catch (Exception e)
        {
            // 찰나의 시간에 디스플레이를 분리한 경우,
            // 관리자 권한이 없어 읽어오지 못한 경우 등...
            Debug.WriteLine($"DisplayInfo 생성 중 오류 발생: {e.Message}");
        }

        return null;
    }

    /// <summary>
    /// 활성화된 디스플레이 정보 목록을 불러오는 함수
    /// </summary>
    /// <returns>활성화된 디스플레이 정보 목록</returns>
    public static List<DisplayInfo> GetDisplayInfos()
    {
        // 반환값 리스트 선언
        List<DisplayInfo> displayInfos = new();

        // 1. 인스턴스 ID 목록 가져오기
        var instanceIds = GetDisplayInstanceIds();

        // 2. 각 인스턴스 ID로 모니터 정보 가져오기
        foreach(string instanceId in instanceIds)
        {
            var displayInfo = GetDisplayInfo(instanceId);
            if (displayInfo is null) continue;

            displayInfos.Add(displayInfo);
        }

        // 3. 리스트 반환하기
        return displayInfos;
     }

    /// <summary>
    /// 목표 인치수를 만들기 위한 가로 세로 cm 길이를 역산한다.
    /// </summary>
    /// <param name="targetInches"></param>
    /// <param name="widthPx"></param>
    /// <param name="heightPx"></param>
    /// <returns></returns>
    public static TargetSize GetTargetSize(double targetInches, int widthPx, int heightPx)
    {
        /* R = Wpx / Hpx            비율
         * D = Inch * 2.54 (cm)     대각선 길이(cm)
         * Wcm = R * Hcm            가로 길이 (cm)
         * D^2 = Wcm^2 + Hcm^2      피타고라스 법칙 (
         * Hcm = D / sqrt(R^2 + 1)
         */
        // 비율 R (해상도를 알 수 없는 경우 1:1 대신 표준 16:9 폴백)
        double ratio = (widthPx > 0 && heightPx > 0)
            ? (double)widthPx / heightPx
            : 16.0 / 9.0;
        // 대각선 길이(cm) D
        double diagonalCm = targetInches * 2.54;

        // 세로 길이 원본값 (Round로 인한 오차 누적 방지)
        double rawHeightCm = diagonalCm / Math.Sqrt(ratio * ratio + 1.0);
        // 가로 길이 원본값 (Round로 인한 오차 누적 방지)
        double rawWidthCm = ratio * rawHeightCm;

        // 세로 길이 (cm): 1 바이트 범위인 1 ~ 255 범위로 제한
        int heightCm = Math.Clamp((int)Math.Round(rawHeightCm), 1, 255);
        // 가로 길이 (cm): 1 바이트 범위인 1 ~ 255 범위로 제한
        int widthCm = Math.Clamp((int)Math.Round(rawWidthCm), 1, 255);

        double calcInches = Math.Round(Math.Sqrt(widthCm * widthCm + heightCm * heightCm) / 2.54, 1);

        return new TargetSize(widthCm, heightCm, calcInches);
    }

    /// <summary>
    /// 지정한 모니터 EDID의 가로 세로(cm) 길이를 수정하고 장치를 재시작한다. (관리자 권한 필요)
    /// </summary>
    /// <param name="displayInstanceId"></param>
    /// <param name="widthCm"></param>
    /// <param name="heightCm"></param>
    /// <returns></returns>
    public static DisplayOperationResult ApplyEdid(
        string displayInstanceId,
        int widthCm,
        int heightCm,
        bool preserveScale = true)
    {
        
        string edidKeyAddress = $@"{EnumDisplayRoot}\{displayInstanceId}\Device Parameters";
        try
        {
            /* 0. 배율 유지 옵션이 켜져 있으면 재시작 전 현재 배율 정보를 저장 */
            DisplayScaleInfo? savedScale = preserveScale && DisplayScaleService.TryGetScaleInfo(displayInstanceId, out var beforeScale)
                ? beforeScale
                : null;

            /* 1. 해당 모니터의 Device Parameter를 쓰기 가능으로 열기 
             *  권한 없으면 Security Exception 던짐
             */
            using var edidKey = Registry.LocalMachine.OpenSubKey(edidKeyAddress, writable: true);
            if (edidKey is null)
                return new DisplayOperationResult(DisplayOperationStatus.DisplayNotFound);

            /* 2. edid 바이트 배열이 정상인지 확인 */
            if (edidKey.GetValue("EDID") is not byte[] currentEdid || currentEdid.Length < 128)
                return new DisplayOperationResult(DisplayOperationStatus.InvalidEdid);

            byte[] baseEdid;
            // 백업본이 있으면 해당 백업을 복사해 사용
            if (edidKey.GetValue("EDID_BACKUP") is byte[] existBackup && existBackup.Length >= 128)
            {
                baseEdid = (byte[])existBackup.Clone();
            }
            // 백업본이 없으면 새로운 백업을 추가
            else
            {
                baseEdid = (byte[])currentEdid.Clone();
                edidKey.SetValue("EDID_BACKUP", baseEdid, RegistryValueKind.Binary);
            }

            /* 3. edid 수정 시작 */
            byte[] patchedEdid = (byte[])baseEdid.Clone();
            PatchEdidBytes(patchedEdid, widthCm, heightCm);

            /* 4. 수정된 edid를 레지스트리에 저장 */
            /* 4-1. 기본 edid값 갱신 */
            edidKey.SetValue("EDID", patchedEdid, RegistryValueKind.Binary);

            /* 4-2. 재부팅 후에도 유지되도록 EDID_OVERRIDE 값 설정 */
            {
                using var edidOverrideKey = edidKey.CreateSubKey("EDID_OVERRIDE");
                /* Window 규격 상, EDID_OVERRIDE\0에 기본 블럭(128바이트)만 잘라서 넣음 */
                byte[] block0 = new byte[128];
                Array.Copy(patchedEdid, 0, block0, 0, 128);
                edidOverrideKey.SetValue("0", block0, RegistryValueKind.Binary);
            }

            /* 5. 수정 사항 반영을 위해 모니터 재시작 → 배율 복원 → 터치 키보드 재시작 */
            var restartResult = RestartDisplayDevice(displayInstanceId);
            FinalizeDisplayChange(displayInstanceId, restartResult, savedScale);
            return restartResult;
        }
        catch (UnauthorizedAccessException e)
        {
            Debug.WriteLine($"EDID 수정 권한 오류: {e.Message}");
            return new DisplayOperationResult(DisplayOperationStatus.AccessDenied, e.Message);
        }
        catch (System.Security.SecurityException e)
        {
            Debug.WriteLine($"EDID 수정 보안 오류: {e.Message}");
            return new DisplayOperationResult(DisplayOperationStatus.AccessDenied, e.Message);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"EDID 수정 중 오류 발생: {e.Message}");
            return new DisplayOperationResult(DisplayOperationStatus.UnknownError, e.Message);
        }
    }

    public static DisplayOperationResult RestoreEdid(string displayInstanceId, bool preserveScale = true)
    {
        /* Device Parameters 주소 */
        string edidKeyAddress = $@"{EnumDisplayRoot}\{displayInstanceId}\Device Parameters";
        try
        {
            /* 0. 배율 유지 옵션이 켜져 있으면 재시작 전 현재 배율 정보를 저장 */
            DisplayScaleInfo? savedScale = preserveScale && DisplayScaleService.TryGetScaleInfo(displayInstanceId, out var beforeScale)
                ? beforeScale
                : null;

            /* 1. 해당 모니터의 Device Parameter를 쓰기 가능으로 열기 
             *  권한 없으면 Security Exception 던짐
             */
            using var edidKey = Registry.LocalMachine.OpenSubKey(edidKeyAddress, writable: true);
            if (edidKey is null)
                return new DisplayOperationResult(DisplayOperationStatus.DisplayNotFound);

            /* 2. 백업해둔 EDID 확인 */
            if (edidKey.GetValue("EDID_BACKUP") is not byte[] backupEdid || backupEdid.Length < 128)
                return new DisplayOperationResult(DisplayOperationStatus.BackupNotFound);

            /* 3. Windows 커널이 원본 크기를 다시 메모리에 로드하도록 EDID_OVERRIDE\0 에 먼저 원본을 주입 */
            {
                using var edidOverrideKey = edidKey.CreateSubKey("EDID_OVERRIDE");
                byte[] block0 = new byte[128];
                Array.Copy(backupEdid, 0, block0, 0, 128);
                edidOverrideKey.SetValue("0", block0, RegistryValueKind.Binary);
            }
            edidKey.SetValue("EDID", backupEdid, RegistryValueKind.Binary);

            /* 4. 모니터 드라이버 재시작 (커널이 원본 EDID를 읽어 반영함) */
            var restartResult = RestartDisplayDevice(displayInstanceId);

            /* 5. 커널 반영 직후 EDID_OVERRIDE 하위 키를 제거하고 원본 EDID를 최종 기록
             *    (가상 디스플레이 드라이버 등은 EDID_OVERRIDE 삭제 시점에 최종 EDID/DPI를
             *     재평가하므로, 배율 복원은 반드시 키 삭제 이후에 수행한다) */
            edidKey.DeleteSubKeyTree("EDID_OVERRIDE", throwOnMissingSubKey: false);
            edidKey.SetValue("EDID", backupEdid, RegistryValueKind.Binary);

            /* 6. 배율 복원 → 터치키보드 재시작 */
            FinalizeDisplayChange(displayInstanceId, restartResult, savedScale);

            return restartResult;
        }
        catch (UnauthorizedAccessException e)
        {
            Debug.WriteLine($"EDID 복구 권한 오류: {e.Message}");
            return new DisplayOperationResult(DisplayOperationStatus.AccessDenied, e.Message);
        }
        catch (System.Security.SecurityException e)
        {
            Debug.WriteLine($"EDID 복구 보안 오류: {e.Message}");
            return new DisplayOperationResult(DisplayOperationStatus.AccessDenied, e.Message);
        }
        catch (Exception e)
        {
            Debug.WriteLine($"EDID 복구 중 오류 발생: {e.Message}");
            return new DisplayOperationResult(DisplayOperationStatus.UnknownError, e.Message);
        }
    }

    /// <summary>
    /// 주어진 edid에 지정한 가로 세로 길이를 적용한다.
    /// </summary>
    /// <param name="edid"></param>
    /// <param name="widthCm"></param>
    /// <param name="heightCm"></param>
    public static void PatchEdidBytes(byte[] edid, int widthCm, int heightCm)
    {
        /* 1. byte로 변환 */
        byte wCm = (byte)Math.Clamp(widthCm, 1, 255);
        byte hCm = (byte)Math.Clamp(heightCm, 1, 255);

        /* 2. 가로세로 물리적 크기 수정 */
        edid[21] = wCm;
        edid[22] = hCm;

        /* 3. Block 0 내 DTD1~DTD4(바이트 54..125) 중 유효한 타이밍 블럭의 mm 단위 크기를 모두 수정 */
        int widthMm = Math.Clamp(wCm * 10, 1, 4095);
        int heightMm = Math.Clamp(hCm * 10, 1, 4095);
        byte widthMmLow = (byte)(widthMm & 0xFF);
        byte heightMmLow = (byte)(heightMm & 0xFF);
        byte sizeMmHigh = (byte)((((widthMm >> 8) & 0x0F) << 4) | ((heightMm >> 8) & 0x0F));

        for (int offset = 54; offset <= 108; offset += 18)
        {
            if (edid.Length < offset + 18) break;
            // 픽셀 클록(offset, offset+1)이 0이 아닌 경우에만 Detailed Timing Descriptor로 간주
            if (edid[offset] == 0 && edid[offset + 1] == 0) continue;

            // 하위 8비트는 +12(가로), +13(세로), 상위 4비트씩 묶어 +14에 저장
            edid[offset + 12] = widthMmLow;
            edid[offset + 13] = heightMmLow;
            edid[offset + 14] = sizeMmHigh;
        }

        /* 4. checksum (127) 다시 계산 
         *  0에서 127번 바이트까지 모두 더하고, 이 합이 256으로 나누어 떨어져야 함
         */
        int sum = 0;
        for (int i = 0; i < 127; i++)
        {
            sum += edid[i];
        }
        edid[127] = (byte)((256 - (sum % 256)) % 256);
    }

    public static string ParseDisplayName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return "Generic Monitor";

        string[] partsName = rawName.Split(';');
        if (partsName.Length == 1)
        {
            return rawName.Trim();
        }
        if (partsName.Length == 2)
        {
            string candidate = partsName[1].Trim();
            return string.IsNullOrWhiteSpace(candidate) ? "Generic Monitor" : candidate;
        }

        string named = partsName[2].Replace("(", "").Replace(")", "").Trim();
        if (!string.IsNullOrWhiteSpace(named)) return named;

        string fallback = partsName[1].Trim();
        return string.IsNullOrWhiteSpace(fallback) ? "Generic Monitor" : fallback;
    }

    public static (int WidthPx, int HeightPx) ExtractNativeResolution(byte[] edid)
    {
        for (int offset = 54; offset <= 108; offset += 18)
        {
            if (edid.Length < offset + 18) break;
            if (edid[offset] == 0 && edid[offset + 1] == 0) continue;

            int dtdW = edid[offset + 2] | ((edid[offset + 4] >> 4) << 8);
            int dtdH = edid[offset + 5] | ((edid[offset + 7] >> 4) << 8);
            if (dtdW >= 640 && dtdH >= 480)
            {
                return (dtdW, dtdH);
            }
        }

        return (0, 0);
    }

    public static (int WidthCm, int HeightCm) ExtractPhysicalSizeCm(byte[] edid)
    {
        if (edid.Length < 23) return (0, 0);

        // VESA EDID 1.4: byte 21과 22가 모두 0보다 클 때만 실제 물리적 크기(cm)
        // 둘 중 하나가 0이면 종횡비 인코딩 또는 미정의 상태이므로 DTD의 mm 값을 폴백 조회
        if (edid[21] > 0 && edid[22] > 0)
        {
            return (edid[21], edid[22]);
        }

        for (int offset = 54; offset <= 108; offset += 18)
        {
            if (edid.Length < offset + 18) break;
            if (edid[offset] == 0 && edid[offset + 1] == 0) continue;

            int widthMm = edid[offset + 12] | ((edid[offset + 14] >> 4) << 8);
            int heightMm = edid[offset + 13] | ((edid[offset + 14] & 0x0F) << 8);
            if (widthMm >= 10 && heightMm >= 10)
            {
                return (
                    Math.Clamp((int)Math.Round(widthMm / 10.0, MidpointRounding.AwayFromZero), 1, 255),
                    Math.Clamp((int)Math.Round(heightMm / 10.0, MidpointRounding.AwayFromZero), 1, 255)
                );
            }
        }

        return (0, 0);
    }

    private static bool TryGetCurrentResolution(string displayInstanceId, out int widthPx, out int heightPx)
    {
        widthPx = 0;
        heightPx = 0;

        var adapter = new DISPLAY_DEVICEW { cb = (uint)Marshal.SizeOf<DISPLAY_DEVICEW>() };
        for (uint i = 0; PInvoke.EnumDisplayDevices(null, i, ref adapter, 0); i++)
        {
            if (!adapter.StateFlags.HasFlag(DISPLAY_DEVICE_STATE_FLAGS.DISPLAY_DEVICE_ACTIVE)) continue;
            string adapterName = adapter.DeviceName.ToString();

            var monitor = new DISPLAY_DEVICEW { cb = (uint)Marshal.SizeOf<DISPLAY_DEVICEW>() };
            for (uint j = 0; PInvoke.EnumDisplayDevices(adapterName, j, ref monitor, PInvoke.EDD_GET_DEVICE_INTERFACE_NAME); j++)
            {
                if (!monitor.StateFlags.HasFlag(DISPLAY_DEVICE_STATE_FLAGS.DISPLAY_DEVICE_ACTIVE)) continue;

                string[] parts = monitor.DeviceID.ToString().Split('#');
                if (parts.Length < 3) continue;

                string currentId = $@"{parts[1]}\{parts[2]}";
                if (!string.Equals(currentId, displayInstanceId, StringComparison.OrdinalIgnoreCase)) continue;

                var devMode = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
                if (PInvoke.EnumDisplaySettings(adapterName, ENUM_DISPLAY_SETTINGS_MODE.ENUM_CURRENT_SETTINGS, ref devMode)
                    && devMode.dmPelsWidth > 0
                    && devMode.dmPelsHeight > 0)
                {
                    widthPx = (int)devMode.dmPelsWidth;
                    heightPx = (int)devMode.dmPelsHeight;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// pnputil.exe로 해당 디스플레이 장치를 재시작한다.
    /// </summary>
    private static DisplayOperationResult RestartDisplayDevice(string displayInstanceId)
    {
        int exitCode = -1;
        /* pnputil.exe 에 넘길 인자는 "DISPLAY\ABC5D23\1&..." 형태여야 한다. */
        try
        {
            string deviceInstanceAddress = $@"DISPLAY\{displayInstanceId}";
            using var process = Process.Start(
                new ProcessStartInfo(
                    "pnputil.exe",
                    $"/restart-device \"{deviceInstanceAddress}\""
                )
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                }
            );
            // 프로세스 실행 못했으면 에러 반환
            if (process is null)
                return new DisplayOperationResult(DisplayOperationStatus.RestartFailed, "pnputil 실행 실패");

            // 10초 안에 안 끝나면 false 반환됨. 이거 받아서 에러 반환
            if (!process.WaitForExit(10000))
                return new DisplayOperationResult(DisplayOperationStatus.RestartFailed, "pnputil 응답 시간 초과");

            exitCode = process.ExitCode;
            // 정상 종료가 아님 + 재부팅 필요가 아님
            if (exitCode != 0 && exitCode != 3010)
                return new DisplayOperationResult(DisplayOperationStatus.RestartFailed, $"pnputil ExitCode: {exitCode}");
        }
        catch (Exception e)
        {
            Debug.WriteLine($"디스플레이 재시작 중 오류 발생: {e.Message}");
            return new DisplayOperationResult(DisplayOperationStatus.RestartFailed, e.Message);
        }

        return exitCode == 3010
            ? new DisplayOperationResult(DisplayOperationStatus.RebootRequired)
            : new DisplayOperationResult(DisplayOperationStatus.Success);
    }

    /// <summary>
    /// 디스플레이 재시작 후 필요 시 DPI 배율을 복원하고 터치 키보드 프로세스를 재시작한다.
    /// </summary>
    private static void FinalizeDisplayChange(
        string displayInstanceId,
        DisplayOperationResult restartResult,
        DisplayScaleInfo? savedScale)
    {
        if (!restartResult.IsSuccess) return;

        /* 1. 장치 재시작이 즉시 반영(Success)된 경우, 변경 전 DPI 배율을 복원
         *    (터치 키보드 재시작 전에 배율을 먼저 맞춰야 키보드도 정확한 배율로 다시 뜬다) */
        if (restartResult.Status == DisplayOperationStatus.Success && savedScale.HasValue)
        {
            try
            {
                DisplayScaleService.TryRestoreScale(
                    displayInstanceId,
                    savedScale.Value.AbsoluteIndex,
                    savedScale.Value.MinScaleRel);
            }
            catch (Exception e)
            {
                Debug.WriteLine($"디스플레이 배율 복원 중 오류 발생: {e.Message}");
            }
        }

        /* 2. Windows 11 터치 키보드 프로세스(TextInputHost.exe)를 종료시킨다.
         *    윈도우가 종료된 프로세스를 즉시 다시 실행시켜, 변경된 설정이 적용된다. */
        try
        {
            foreach (var process in Process.GetProcessesByName("TextInputHost"))
            {
                try
                {
                    process.Kill();
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"터치 키보드 프로세스 종료 중 오류 발생: {e.Message}");
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch (Exception e)
        {
            Debug.WriteLine($"터치 키보드 프로세스 목록 읽어오는 중 오류 발생: {e.Message}");
        }
    }

    /// <summary>
    /// 가로픽셀, 세로픽셀을 받아 UI에 사용될 비율 문자열을 만들어 반환한다.
    /// </summary>
    /// <param name="width">가로 픽셀</param>
    /// <param name="height">세로 픽셀</param>
    /// <returns></returns>
    public static string GetRatioString(int width, int height)
    {
        if (width <= 0 || height <= 0) return "-";

        double decimalRatio = (double)width / height;

        // 최대 공약수(GCD) 구하기
        int a = width;
        int b = height;
        while (b != 0)
        {
            int tmp = b;
            b = a % b;
            a = tmp;
        }
        int gcd = Math.Max(1, a);

        // 최대 공약수로 나눈 비율
        int rw = width / gcd;
        int rh = height / gcd;

        return $"{rw}:{rh} ({decimalRatio:0.00}:1)";
    }
}
