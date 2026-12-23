import { LyricObserver } from "./lyrics";
import {
    checkConnection,
    config,
    ensureAppRunning,
    restoreConfigFromFile,
    sendQuitBeacon,
    syncAllConfig,
    syncCurrentLyrics,
    syncTimelineAndPlayback,
    updateLyrics,
} from "./config";
import { createConfigView } from "./ui/config";

let lyricObserver: LyricObserver | null = null;
let healthTimer: number | null = null;
let wasConnected = false;
let quitHooked = false;

function onLoad(this: any): void {
    try {
        const pluginPath =
            (this && typeof this.pluginPath === "string" ? this.pluginPath : undefined) ??
            (typeof plugin !== "undefined" && typeof plugin.pluginPath === "string"
                ? plugin.pluginPath
                : undefined);

        if (!config.font_family) {
            config.font_family = "Microsoft YaHei UI";
        }

        if (!lyricObserver) {
            lyricObserver = new LyricObserver(
                (lyrics, index, hasTranslation, active) => {
                    try {
                        const lyric = lyrics[index];
                        const primary = lyric?.text ?? "";
                        const secondary = hasTranslation
                            ? lyric?.translation ?? ""
                            : lyrics[index + 1]?.text ?? "";
                        updateLyrics(primary, secondary, active);
                    } catch (error) {
                        console.error("[FloatingLyrics] 更新歌词出错:", error);
                    }
                },
            );
        }
        lyricObserver.start();

        // 自动检测并拉起插件包内置的 FloatingLyrics.exe，实现单插件体验
        void ensureAppRunning(pluginPath)
            .then((ok) => {
                wasConnected = ok;
                return restoreConfigFromFile();
            })
            .then(() => {
                syncTimelineAndPlayback();
                syncCurrentLyrics();
            })
            .catch((error) => {
                console.error("[FloatingLyrics] 初始化失败:", error);
            });

        // 网易云退出时自动关闭悬浮窗
        if (!quitHooked) {
            quitHooked = true;
            window.addEventListener("beforeunload", () => {
                sendQuitBeacon();
            });
        }

        // 定期检测悬浮窗状态，重连后自动同步配置、时间轴与当前歌词
        if (healthTimer === null) {
            healthTimer = window.setInterval(async () => {
                const ok = await checkConnection();
                if (ok && !wasConnected) {
                    syncAllConfig();
                    syncTimelineAndPlayback();
                    syncCurrentLyrics();
                }
                wasConnected = ok;
            }, 2500);
        }
    } catch (error) {
        console.error("[FloatingLyrics] 插件初始化失败:", error);
    }
}

plugin.onLoad(onLoad);
plugin.onConfig(() => createConfigView());
