/**
 * 插件配置管理与 FloatingLyrics 悬浮窗本地 HTTP 通信。
 *
 * 与原版 TaskbarLyrics 不同：不再调用 native.dll，
 * 而是通过 http://127.0.0.1:47321 与独立的 FloatingLyrics.exe 悬浮窗通信，
 * 保留 BetterNCM 文件持久化（config.json）防止退出丢失配置。
 */

import type { ActiveChar } from "./lyrics";

export const BRIDGE_URL = "http://127.0.0.1:47321";

export const DWRITE_TEXT_ALIGNMENT = Object.freeze({
    LEADING: 0,
    TRAILING: 1,
    CENTER: 2,
    JUSTIFIED: 3,
} as const);

export const DWRITE_FONT_WEIGHT = Object.freeze({
    THIN: 100,
    EXTRA_LIGHT: 200,
    LIGHT: 300,
    NORMAL: 400,
    MEDIUM: 500,
    SEMI_BOLD: 600,
    BOLD: 700,
    EXTRA_BOLD: 800,
    BLACK: 900,
} as const);

export const DWRITE_FONT_STYLE = Object.freeze({
    NORMAL: 0,
    OBLIQUE: 1,
    ITALIC: 2,
} as const);

/** 歌词高亮效果：与 FloatingLyrics.exe 对应 */
export const KARAOKE_EFFECT = Object.freeze({
    NONE: 0,
    GRADIENT_COVER: 2,
    OUTLINE_CHARACTER: 3,
    OUTLINE_COVER: 4,
    SCALE_SHADOW_CHARACTER: 5,
    SCALE_SHADOW_COVER: 6,
} as const);

export interface PluginConfig {
    font_family: string;
    line_spacing: number;
    karaoke_effect: number;
    // 悬浮窗专属设置
    locked: boolean;
    always_on_top: boolean;
    show_background: boolean;
    bg_color: number;
    bg_radius: number;
    text_shadow: boolean;
    padding_x: number;
    padding_y: number;
    // 主歌词样式
    color_primary: number;
    size_primary: number;
    underline_primary: boolean;
    strikethrough_primary: boolean;
    weight_primary: number;
    slope_primary: number;
    align_primary: number;
    // 副歌词样式
    color_secondary: number;
    size_secondary: number;
    underline_secondary: boolean;
    strikethrough_secondary: boolean;
    weight_secondary: number;
    slope_secondary: number;
    align_secondary: number;
}

export const DEFAULT_CONFIG: PluginConfig = {
    font_family: "Microsoft YaHei UI",
    line_spacing: 4,
    karaoke_effect: KARAOKE_EFFECT.GRADIENT_COVER,
    locked: false,
    always_on_top: true,
    show_background: true,
    bg_color: 0x7a18181c,
    bg_radius: 16,
    text_shadow: true,
    padding_x: 24,
    padding_y: 12,
    color_primary: 0xffffffff,
    size_primary: 24,
    underline_primary: false,
    strikethrough_primary: false,
    weight_primary: DWRITE_FONT_WEIGHT.SEMI_BOLD,
    slope_primary: DWRITE_FONT_STYLE.NORMAL,
    align_primary: DWRITE_TEXT_ALIGNMENT.CENTER,
    color_secondary: 0xccffffff,
    size_secondary: 15,
    underline_secondary: false,
    strikethrough_secondary: false,
    weight_secondary: DWRITE_FONT_WEIGHT.NORMAL,
    slope_secondary: DWRITE_FONT_STYLE.NORMAL,
    align_secondary: DWRITE_TEXT_ALIGNMENT.CENTER,
};

function readConfig<K extends keyof PluginConfig>(key: K): PluginConfig[K] {
    return plugin.getConfig(key, DEFAULT_CONFIG[key]);
}

const FILE_CONFIG_KEY = "floating_lyrics_config";
let fileConfigReady = false;

async function readConfigFile(): Promise<Partial<PluginConfig> | null> {
    try {
        const raw = await betterncm.app.readConfig(FILE_CONFIG_KEY, "");
        if (raw) {
            const parsed = JSON.parse(raw);
            if (parsed && typeof parsed === "object") {
                return parsed as Partial<PluginConfig>;
            }
        }
    } catch (error) {
        console.error("[FloatingLyrics] 读取文件配置失败:", error);
    }
    return null;
}

function writeConfigFile(): void {
    if (!fileConfigReady) {
        return;
    }
    const obj: Record<string, unknown> = {};
    for (const key of Object.keys(DEFAULT_CONFIG) as (keyof PluginConfig)[]) {
        obj[key] = readConfig(key);
    }
    Promise.resolve(
        betterncm.app.writeConfig(FILE_CONFIG_KEY, JSON.stringify(obj)),
    ).catch((error) => {
        console.error("[FloatingLyrics] 写入文件配置失败:", error);
    });
}

// ============ HTTP 桥接客户端 ============

let connected = false;
let lastFailLogAt = 0;

function postJson(path: string, body: unknown): void {
    fetch(`${BRIDGE_URL}${path}`, {
        method: "POST",
        // 使用 text/plain 避免触发 CORS OPTIONS 预检请求
        headers: { "Content-Type": "text/plain;charset=UTF-8" },
        body: JSON.stringify(body),
    })
        .then((res) => {
            if (res.ok) {
                connected = true;
            }
        })
        .catch((err) => {
            connected = false;
            const now = Date.now();
            if (now - lastFailLogAt > 10000) {
                lastFailLogAt = now;
                console.warn("[FloatingLyrics] 无法连接到悬浮窗程序:", err);
            }
        });
}

export async function checkConnection(): Promise<boolean> {
    try {
        const res = await fetch(`${BRIDGE_URL}/api/health`, { method: "GET" });
        connected = res.ok;
        return connected;
    } catch {
        connected = false;
        return false;
    }
}

export function isBridgeConnected(): boolean {
    return connected;
}

export function sendWindowAction(
    action: "show" | "hide" | "toggle" | "lock" | "unlock" | "toggle_lock" | "reset_position" | "quit",
): void {
    postJson("/api/window", { action });
}

/** 退出前发送关闭指令（keepalive 确保页面卸载时仍可发出） */
export function sendQuitBeacon(): void {
    try {
        const body = JSON.stringify({ action: "quit" });
        if (typeof navigator !== "undefined" && typeof navigator.sendBeacon === "function") {
            const blob = new Blob([body], { type: "text/plain;charset=UTF-8" });
            navigator.sendBeacon(`${BRIDGE_URL}/api/window`, blob);
            return;
        }
        fetch(`${BRIDGE_URL}/api/window`, {
            method: "POST",
            headers: { "Content-Type": "text/plain;charset=UTF-8" },
            body,
            keepalive: true,
        }).catch(() => {});
    } catch {
        // ignore
    }
}

/** 自动拉起打包在插件目录内的 FloatingLyrics.exe（如果尚未运行） */
export async function ensureAppRunning(pluginRootPath?: string): Promise<boolean> {
    if (await checkConnection()) {
        return true;
    }
    try {
        const candidates: string[] = [];
        if (pluginRootPath) {
            candidates.push(`${pluginRootPath}\\app\\FloatingLyrics.exe`);
        }
        try {
            const dataPath = await betterncm.app.getDataPath();
            if (dataPath) {
                candidates.push(`${dataPath}\\plugins_runtime\\floating_lyrics_extension\\app\\FloatingLyrics.exe`);
            }
        } catch {}

        for (const exePath of candidates) {
            const exists = await betterncm.fs.exists(exePath).catch(() => false);
            if (exists) {
                // 使用 cmd start "" 脱离网易云控制台静默拉起
                await betterncm.app.exec(`cmd /c start "" "${exePath}"`);
                for (let i = 0; i < 12; i++) {
                    await betterncm.utils.delay(300);
                    if (await checkConnection()) {
                        return true;
                    }
                }
                return false;
            }
        }
    } catch (error) {
        console.warn("[FloatingLyrics] 自动启动 FloatingLyrics.exe 失败:", error);
    }
    return false;
}

function pushConfigToApp<K extends keyof PluginConfig>(key: K, value: PluginConfig[K]): void {
    postJson("/api/config", { key, value });
}

export function syncAllConfig(): void {
    const items: Record<string, unknown> = {};
    for (const key of Object.keys(DEFAULT_CONFIG) as (keyof PluginConfig)[]) {
        items[key] = readConfig(key);
    }
    postJson("/api/config", { items });
}

export async function restoreConfigFromFile(): Promise<void> {
    const data = await readConfigFile();
    if (data) {
        for (const key of Object.keys(DEFAULT_CONFIG) as (keyof PluginConfig)[]) {
            if (data[key] !== undefined) {
                plugin.setConfig(key, data[key] as PluginConfig[keyof PluginConfig]);
            }
        }
    }
    fileConfigReady = true;
    writeConfigFile();
    syncAllConfig();
}

function writeConfig<K extends keyof PluginConfig>(key: K, value: PluginConfig[K]): void {
    plugin.setConfig(key, value);
    writeConfigFile();
    pushConfigToApp(key, value);
}

export const config: PluginConfig = new Proxy(
    { ...DEFAULT_CONFIG } as PluginConfig,
    {
        get(target, property) {
            const key = property as keyof PluginConfig;
            if (key in DEFAULT_CONFIG) {
                return readConfig(key);
            }
            return (target as any)[property];
        },
        set(target, property, value) {
            const key = property as keyof PluginConfig;
            if (key in DEFAULT_CONFIG) {
                writeConfig(key, value);
                return true;
            }
            (target as any)[property] = value;
            return true;
        },
    },
);

const lastLyrics = { primary: " ", secondary: " " };
const lastActive = { offset: -1, length: 0, progress: 0 };
let lastTimeline: unknown = null;
let lastPlayback: { song_id: number; time: number; playing: boolean; seek: boolean } | null = null;
let lastPlaybackSentAt = 0;

export function sendTimeline(payload: {
    song_id: number;
    song_name?: string;
    artists?: string;
    cover_url?: string;
    has_translation: boolean;
    duration: number;
    lines: Array<{
        time: number;
        text: string;
        translation?: string;
        words?: Array<{ text: string; start: number; duration: number }>;
    }>;
}): void {
    lastTimeline = payload;
    postJson("/api/timeline", payload);
}

export function sendPlayback(
    songId: number,
    time: number,
    playing: boolean,
    seek = false,
): void {
    const now = Date.now();
    const stateChanged = !lastPlayback || lastPlayback.playing !== playing || lastPlayback.song_id !== songId;
    lastPlayback = { song_id: songId, time, playing, seek };
    // 普通进度锚点节流 1.2s，状态变化 / seek / 切歌立即发送
    if (!seek && !stateChanged && now - lastPlaybackSentAt < 1200) {
        return;
    }
    lastPlaybackSentAt = now;
    postJson("/api/playback", { song_id: songId, time, playing, seek });
}

export function syncTimelineAndPlayback(): void {
    if (lastTimeline) {
        postJson("/api/timeline", lastTimeline);
    }
    if (lastPlayback) {
        postJson("/api/playback", { ...lastPlayback, seek: true });
    }
}

export function updateConfig(): void {
    syncAllConfig();
}

export function reportLog(msg: string): void {
    fetch(`${BRIDGE_URL}/api/log`, {
        method: "POST",
        headers: { "Content-Type": "text/plain;charset=UTF-8" },
        body: msg,
    }).catch(() => {});
}

/** 重新发送当前缓存的歌词与高亮（用于悬浮窗晚于网易云启动或重连后立即恢复显示） */
export function syncCurrentLyrics(): void {
    if (!lastLyrics.primary.trim() && !lastLyrics.secondary.trim()) {
        return;
    }
    postJson("/api/lyrics", {
        primary: lastLyrics.primary,
        secondary: lastLyrics.secondary,
        active_offset: lastActive.offset,
        active_length: lastActive.length,
        active_progress: lastActive.progress,
    });
}

export function updateLyrics(
    primary: string,
    secondary: string,
    active?: ActiveChar,
): void {
    const nextPrimary = primary || " ";
    const nextSecondary = secondary || " ";
    const nextOffset =
        active && config.karaoke_effect !== KARAOKE_EFFECT.NONE ? active.offset : -1;
    const nextLength =
        active && config.karaoke_effect !== KARAOKE_EFFECT.NONE ? active.length : 0;
    const nextProgress =
        active && config.karaoke_effect !== KARAOKE_EFFECT.NONE
            ? Math.max(0, Math.min(1000, Math.round((active.progress ?? 0) * 1000)))
            : 0;

    const lyricsChanged =
        lastLyrics.primary !== nextPrimary || lastLyrics.secondary !== nextSecondary;
    const activeChanged =
        lastActive.offset !== nextOffset ||
        lastActive.length !== nextLength ||
        lastActive.progress !== nextProgress;
    if (!lyricsChanged && !activeChanged) {
        return;
    }

    lastLyrics.primary = nextPrimary;
    lastLyrics.secondary = nextSecondary;
    lastActive.offset = nextOffset;
    lastActive.length = nextLength;
    lastActive.progress = nextProgress;

    postJson("/api/lyrics", {
        primary: nextPrimary,
        secondary: nextSecondary,
        active_offset: nextOffset,
        active_length: nextLength,
        active_progress: nextProgress,
    });
}
