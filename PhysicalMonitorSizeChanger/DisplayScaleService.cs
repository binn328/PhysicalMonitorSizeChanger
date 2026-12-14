using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PhysicalMonitorSizeChanger;

/// <summary>
/// Windows CCD(Connecting and Configuring Displays) API를 이용해
/// 특정 모니터의 DPI 배율 단계를 조회하고 복원한다.
/// </summary>
public readonly record struct DisplayScaleInfo(
    int MinScaleRel,
    int CurScaleRel,
    int MaxScaleRel
)
{
    /// <summary>
    /// Windows 표준 배율 단계표에서의 절대 인덱스 (0=100%, 1=125%, 2=150%, ...)
    /// </summary>
    public int AbsoluteIndex => CurScaleRel - MinScaleRel;

    private static readonly int[] StandardScalePercents =
        [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];

    public int ScalePercent =>
        AbsoluteIndex >= 0 && AbsoluteIndex < StandardScalePercents.Length
            ? StandardScalePercents[AbsoluteIndex]
            : 100;
}

public static class DisplayScaleService
{
    private const uint QdcOnlyActivePaths = 0x00000002;
    private const int DisplayConfigDeviceInfoGetTargetName = 2;
    private const int DisplayConfigDeviceInfoGetDpiScale = -3;
    private const int DisplayConfigDeviceInfoSetDpiScale = -4;

    /// <summary>
    /// 저장해 둔 절대 배율 인덱스를 새 권장 배율 기준의 상대 단계로 역산한다.
    /// </summary>
    public static int CalculateTargetRelativeScale(int savedAbsoluteIndex, int newMinScaleRel, int newMaxScaleRel)
    {
        return Math.Clamp(savedAbsoluteIndex + newMinScaleRel, newMinScaleRel, newMaxScaleRel);
    }

    /// <summary>
    /// 지정한 디스플레이 인스턴스 ID에 해당하는 활성 모니터의 현재 DPI 배율 정보를 조회한다.
    /// </summary>
    public static bool TryGetScaleInfo(string displayInstanceId, out DisplayScaleInfo scaleInfo)
    {
        scaleInfo = default;
        if (!TryFindDisplaySource(displayInstanceId, out var adapterId, out uint sourceId))
        {
            return false;
        }

        return TryGetSourceDpiScale(adapterId, sourceId, out scaleInfo);
    }

    /// <summary>
    /// 장치 재시작 후 대상 모니터가 다시 활성화될 때까지 대기한 뒤,
    /// 이전에 저장한 절대 배율 인덱스로 DPI 배율을 복원한다.
    /// Windows/드라이버가 비동기로 권장 배율을 뒤늦게 덮어쓰는 경우를 막기 위해
    /// 안정화 구간 동안 주기적으로 재확인하며 복원한다.
    /// </summary>
    public static bool TryRestoreScale(
        string displayInstanceId,
        int savedAbsoluteIndex,
        int? previousMinScaleRel = null,
        int maxWaitMs = 4000)
    {
        var sw = Stopwatch.StartNew();

        // 1. pnputil 재시작 직후 모니터 경로가 다시 활성화될 때까지 대기
        bool found = false;
        while (sw.ElapsedMilliseconds < maxWaitMs)
        {
            if (TryFindDisplaySource(displayInstanceId, out _, out _))
            {
                found = true;
                break;
            }
            Thread.Sleep(100);
        }

        if (!found)
        {
            Debug.WriteLine($"배율 복원 실패: 재시작 후 디스플레이 경로를 찾지 못함 ({displayInstanceId})");
            return false;
        }

        // 2. Windows가 새 EDID 기반 권장 배율(MinScaleRel)을 반영하고 안정화할 때까지
        //    최대 3초 동안 250ms 간격으로 확인하며 목표 절대 배율을 유지한다.
        const int settleWindowMs = 3000;
        const int pollIntervalMs = 250;
        var settleSw = Stopwatch.StartNew();

        bool anyApplied = false;
        bool observedMinChange = false;
        int stableHits = 0;

        while (settleSw.ElapsedMilliseconds < settleWindowMs)
        {
            if (TryFindDisplaySource(displayInstanceId, out var adapterId, out uint sourceId)
                && TryGetSourceDpiScale(adapterId, sourceId, out var current))
            {
                if (previousMinScaleRel.HasValue && current.MinScaleRel != previousMinScaleRel.Value)
                {
                    observedMinChange = true;
                }

                int targetRel = CalculateTargetRelativeScale(savedAbsoluteIndex, current.MinScaleRel, current.MaxScaleRel);

                if (current.CurScaleRel != targetRel)
                {
                    int status = SetSourceDpiScale(adapterId, sourceId, targetRel);
                    if (status == 0)
                    {
                        anyApplied = true;
                    }
                    stableHits = 0;
                }
                else
                {
                    stableHits++;
                    // 새 EDID의 권장 배율 변경이 이미 감지되었고, 그 이후 3회(750ms) 연속 목표 배율이 유지되면 조기 종료
                    if (observedMinChange && stableHits >= 3)
                    {
                        break;
                    }
                }
            }
            else
            {
                stableHits = 0;
            }

            Thread.Sleep(pollIntervalMs);
        }

        return anyApplied || stableHits > 0;
    }

    private static int SetSourceDpiScale(Luid adapterId, uint sourceId, int targetRel)
    {
        var setPacket = new DisplayConfigSourceDpiScaleSet
        {
            Header = new DisplayConfigDeviceInfoHeader
            {
                Type = DisplayConfigDeviceInfoSetDpiScale,
                Size = (uint)Marshal.SizeOf<DisplayConfigSourceDpiScaleSet>(),
                AdapterId = adapterId,
                Id = sourceId
            },
            ScaleRel = targetRel
        };

        int status = DisplayConfigSetDeviceInfo(ref setPacket);
        if (status != 0)
        {
            Debug.WriteLine($"배율 복원 API 실패 (Status={status}, TargetRel={targetRel})");
        }
        return status;
    }

    private static bool TryGetSourceDpiScale(Luid adapterId, uint sourceId, out DisplayScaleInfo scaleInfo)
    {
        scaleInfo = default;

        var getPacket = new DisplayConfigSourceDpiScaleGet
        {
            Header = new DisplayConfigDeviceInfoHeader
            {
                Type = DisplayConfigDeviceInfoGetDpiScale,
                Size = (uint)Marshal.SizeOf<DisplayConfigSourceDpiScaleGet>(),
                AdapterId = adapterId,
                Id = sourceId
            }
        };

        int status = DisplayConfigGetDeviceInfo(ref getPacket);
        if (status != 0)
        {
            Debug.WriteLine($"배율 조회 API 실패 (Status={status})");
            return false;
        }

        scaleInfo = new DisplayScaleInfo(getPacket.MinScaleRel, getPacket.CurScaleRel, getPacket.MaxScaleRel);
        return true;
    }

    private static bool TryFindDisplaySource(string displayInstanceId, out Luid adapterId, out uint sourceId)
    {
        adapterId = default;
        sourceId = 0;

        for (int attempt = 0; attempt < 3; attempt++)
        {
            int sizeStatus = GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out uint pathCount, out uint modeCount);
            if (sizeStatus != 0 || pathCount == 0)
            {
                return false;
            }

            var paths = new DisplayConfigPathInfo[pathCount];
            var modes = new DisplayConfigModeInfo[modeCount];

            int queryStatus = QueryDisplayConfig(
                QdcOnlyActivePaths,
                ref pathCount,
                paths,
                ref modeCount,
                modes,
                IntPtr.Zero);

            // ERROR_INSUFFICIENT_BUFFER (122): 디스플레이 토폴로지 변경 직중이면 재시도
            if (queryStatus == 122)
            {
                continue;
            }
            if (queryStatus != 0)
            {
                return false;
            }

            for (int i = 0; i < pathCount; i++)
            {
                var path = paths[i];
                var targetName = new DisplayConfigTargetDeviceName
                {
                    Header = new DisplayConfigDeviceInfoHeader
                    {
                        Type = DisplayConfigDeviceInfoGetTargetName,
                        Size = (uint)Marshal.SizeOf<DisplayConfigTargetDeviceName>(),
                        AdapterId = path.TargetInfo.AdapterId,
                        Id = path.TargetInfo.Id
                    }
                };

                if (DisplayConfigGetDeviceInfo(ref targetName) != 0)
                {
                    continue;
                }

                string devicePath = targetName.MonitorDevicePath ?? "";
                string[] parts = devicePath.Split('#');
                if (parts.Length < 3)
                {
                    continue;
                }

                string currentInstanceId = $@"{parts[1]}\{parts[2]}";
                if (string.Equals(currentInstanceId, displayInstanceId, StringComparison.OrdinalIgnoreCase))
                {
                    adapterId = path.SourceInfo.AdapterId;
                    sourceId = path.SourceInfo.Id;
                    return true;
                }
            }

            return false;
        }

        return false;
    }

    #region Native CCD Interop

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigRational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public DisplayConfigRational RefreshRate;
        public uint ScanLineOrdering;
        public int TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigPathInfo
    {
        public DisplayConfigPathSourceInfo SourceInfo;
        public DisplayConfigPathTargetInfo TargetInfo;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigModeInfo
    {
        public uint InfoType;
        public uint Id;
        public Luid AdapterId;
        // 48-byte union payload (DISPLAYCONFIG_TARGET_MODE / DISPLAYCONFIG_SOURCE_MODE)
        public ulong Union0;
        public ulong Union1;
        public ulong Union2;
        public ulong Union3;
        public ulong Union4;
        public ulong Union5;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigDeviceInfoHeader
    {
        public int Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayConfigTargetDeviceName
    {
        public DisplayConfigDeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string MonitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigSourceDpiScaleGet
    {
        public DisplayConfigDeviceInfoHeader Header;
        public int MinScaleRel;
        public int CurScaleRel;
        public int MaxScaleRel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DisplayConfigSourceDpiScaleSet
    {
        public DisplayConfigDeviceInfoHeader Header;
        public int ScaleRel;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(
        uint flags,
        out uint numPathArrayElements,
        out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements,
        [Out] DisplayConfigPathInfo[] pathArray,
        ref uint numModeInfoArrayElements,
        [Out] DisplayConfigModeInfo[] modeInfoArray,
        IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(
        ref DisplayConfigTargetDeviceName requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(
        ref DisplayConfigSourceDpiScaleGet requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigSetDeviceInfo(
        ref DisplayConfigSourceDpiScaleSet setPacket);

    #endregion
}
