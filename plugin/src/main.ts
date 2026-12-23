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
let lastQueuePushAt = 0;

function syncPlayQueue(): void {
    const now = Date.now();
    if (now - lastQueuePushAt < 8000) return;
    lastQueuePushAt = now;

    try {
        // 尝试从网易云内部播放器存储/接口读取真实播放队列
        const candidates: any[] = [];
        const rawLS = localStorage.getItem("playing_list") ?? localStorage.getItem("NM_PLAYING_LIST");
        if (rawLS) {
            try {
                const parsed = JSON.parse(rawLS);
                if (Array.isArray(parsed)) candidates.push(...parsed);
            } catch {}
        }

        const win = globalThis as any;
        const ch = win.channel;
        if (ch && typeof ch.call === "function" && candidates.length === 0) {
            try {
                ch.call("audioplayer.getPlayingList", (res: any) => {
                    const list = Array.isArray(res) ? res : (Array.isArray(res?.list) ? res.list : []);
                    pushQueueItems(list);
                }, []);
                return;
            } catch {}
        }

        if (candidates.length > 0) {
            pushQueueItems(candidates);
        }
    } catch {
        // ignore
    }
}

function pushQueueItems(rawList: any[]): void {
    if (!Array.isArray(rawList) || rawList.length === 0) return;
    const mapped = rawList
        .slice(0, 30)
        .map((item) => {
            const track = item?.track ?? item?.song ?? item;
            const id = Number(track?.id ?? track?.songId ?? 0);
            const name = String(track?.name ?? track?.title ?? "");
            const artists = Array.isArray(track?.artists ?? track?.ar)
                ? (track.artists ?? track.ar).map((a: any) => a?.name ?? a).join(" / ")
                : String(track?.artist ?? "");
            return { id, name, artists };
        })
        .filter((x) => x.id > 0 && x.name.length > 0);
    if (mapped.length === 0) return;

    fetch("http://127.0.0.1:47321/api/queue", {
        method: "POST",
        headers: { "Content-Type": "text/plain;charset=UTF-8" },
        body: JSON.stringify(mapped),
    }).catch(() => {});
}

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

        // 定期检测悬浮窗状态，重连后自动同步配置、时间轴与当前歌词，并轮询控制指令
        if (healthTimer === null) {
            healthTimer = window.setInterval(async () => {
                const ok = await checkConnection();
                if (ok && !wasConnected) {
                    syncAllConfig();
                    syncTimelineAndPlayback();
                    syncCurrentLyrics();
                }
                wasConnected = ok;
                if (ok) {
                    syncPlayQueue();
                    try {
                        const res = await fetch("http://127.0.0.1:47321/api/commands");
                        if (res.ok) {
                            const data = await res.json();
                            const cmds: Array<{ type: string; song_id?: number }> = data?.commands ?? [];
                            for (const cmd of cmds) {
                                if (cmd.type === "play_song" && cmd.song_id) {
                                    playSongById(cmd.song_id);
                                }
                            }
                        }
                    } catch {
                        // ignore
                    }
                }
            }, 600);
        }
    } catch (error) {
        console.error("[FloatingLyrics] 插件初始化失败:", error);
    }
}

function playSongById(songId: number): void {
    try {
        const ch = (globalThis as any).channel;
        if (ch && typeof ch.call === "function") {
            ch.call("audioplayer.play", () => {}, [songId, "", "", false, false, 0, ""]);
            return;
        }
        if (typeof (globalThis as any).location !== "undefined") {
            (globalThis as any).location.hash = `#/m/song/?id=${songId}`;
        }
    } catch (e) {
        console.warn("[FloatingLyrics] 切歌指令执行失败:", e);
    }
}

plugin.onLoad(onLoad);
plugin.onConfig(() => createConfigView());
