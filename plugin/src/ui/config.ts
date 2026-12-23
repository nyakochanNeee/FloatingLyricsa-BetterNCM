/**
 * FloatingLyrics 配置界面（原生 DOM，跟随系统亮/暗主题）。
 */
import {
    checkConnection,
    config,
    DEFAULT_CONFIG,
    DWRITE_FONT_STYLE,
    DWRITE_FONT_WEIGHT,
    DWRITE_TEXT_ALIGNMENT,
    KARAOKE_EFFECT,
    sendWindowAction,
    updateConfig,
} from "../config";
import type { PluginConfig } from "../config";
import { getCachedFonts, getDefaultFonts, getInstalledFonts } from "../fonts";
import type { FontOption } from "../fonts";
import { version as PLUGIN_VERSION } from "../../package.json";

const LIGHT_VARS: Record<string, string> = {
    "--tl-text": "#333333",
    "--tl-sub-text": "#8c8c8c",
    "--tl-accent": "#ff4d5e",
    "--tl-row-bg": "#ffffff",
    "--tl-row-hover": "#f5f6f8",
    "--tl-control-bg": "#ffffff",
    "--tl-control-border": "#d9d9d9",
    "--tl-switch-off": "#d9d9d9",
};

const DARK_VARS: Record<string, string> = {
    "--tl-text": "#e8e8ea",
    "--tl-sub-text": "#8b8b93",
    "--tl-accent": "#ff6b78",
    "--tl-row-bg": "#2a2a30",
    "--tl-row-hover": "#33333a",
    "--tl-control-bg": "#232328",
    "--tl-control-border": "#3f3f46",
    "--tl-switch-off": "#4a4a52",
};

async function applySystemTheme(container: HTMLElement): Promise<void> {
    let isLight = true;
    try {
        const result = await betterncm.app.isLightTheme();
        isLight =
            result === true ||
            result === 1 ||
            result === "true" ||
            result === "1";
    } catch {
        // default light
    }
    const vars = isLight ? LIGHT_VARS : DARK_VARS;
    for (const [key, value] of Object.entries(vars)) {
        container.style.setProperty(key, value);
    }
}

function createRow(
    title: string,
    subtitle: string,
    control: HTMLElement,
): HTMLElement {
    const row = document.createElement("div");
    row.style.cssText = `
        display: flex;
        align-items: center;
        margin-bottom: 8px;
        padding: 12px 16px;
        border-radius: 10px;
        background-color: var(--tl-row-bg);
        transition: background-color .15s;
    `;
    row.addEventListener("mouseenter", () => {
        row.style.backgroundColor = "var(--tl-row-hover)";
    });
    row.addEventListener("mouseleave", () => {
        row.style.backgroundColor = "var(--tl-row-bg)";
    });

    const textWrap = document.createElement("div");
    textWrap.style.cssText = "flex: 1; min-width: 0;";
    const titleElem = document.createElement("div");
    titleElem.textContent = title;
    titleElem.style.cssText = "font-size: 14px; font-weight: 500; color: var(--tl-text);";
    const subElem = document.createElement("div");
    subElem.textContent = subtitle;
    subElem.style.cssText = "font-size: 12px; color: var(--tl-sub-text); margin-top: 3px;";
    textWrap.appendChild(titleElem);
    textWrap.appendChild(subElem);
    row.appendChild(textWrap);

    const controlWrap = document.createElement("div");
    controlWrap.style.cssText =
        "flex: 0 0 auto; margin-left: 16px; display: flex; align-items: center; gap: 8px;";
    controlWrap.appendChild(control);
    row.appendChild(controlWrap);
    return row;
}

function createButton(label: string, onClick: () => void): HTMLButtonElement {
    const btn = document.createElement("button");
    btn.textContent = label;
    btn.style.cssText = `
        padding: 7px 14px;
        border-radius: 6px;
        border: 1px solid var(--tl-control-border);
        background-color: var(--tl-control-bg);
        color: var(--tl-text);
        font-size: 13px;
        cursor: pointer;
        transition: border-color .15s;
    `;
    btn.addEventListener("mouseenter", () => {
        btn.style.borderColor = "var(--tl-accent)";
    });
    btn.addEventListener("mouseleave", () => {
        btn.style.borderColor = "var(--tl-control-border)";
    });
    btn.addEventListener("click", onClick);
    return btn;
}

function createSelect(
    options: string[] | FontOption[] | Record<string | number, string>,
    currentValue: string | number,
    onChange: (value: string) => void,
    minWidth = "150px",
): HTMLSelectElement {
    const select = document.createElement("select");
    select.style.cssText = `
        padding: 7px 12px;
        border: 1px solid var(--tl-control-border);
        border-radius: 6px;
        min-width: ${minWidth};
        background-color: var(--tl-control-bg);
        color: var(--tl-text);
        font-size: 13px;
        cursor: pointer;
        outline: none;
    `;
    const entries: [string, string][] = Array.isArray(options)
        ? (options as Array<string | FontOption>).map((option) =>
              Array.isArray(option) ? option : [option, option],
          )
        : Object.entries(options).map(([value, text]) => [value, text]);
    for (const [value, text] of entries) {
        const option = document.createElement("option");
        option.value = value;
        option.textContent = text;
        option.selected = value == String(currentValue);
        select.appendChild(option);
    }
    select.addEventListener("change", () => onChange(select.value));
    return select;
}

function fillFontSelect(select: HTMLSelectElement, fonts: FontOption[]): void {
    const currentValue = config.font_family;
    const list = fonts.some((font) => font[0] === currentValue)
        ? fonts
        : [[currentValue, currentValue] as FontOption, ...fonts];
    select.replaceChildren();
    for (const [value, label] of list) {
        const option = document.createElement("option");
        option.value = value;
        option.textContent = label;
        option.selected = value === currentValue;
        select.appendChild(option);
    }
}

function createSlider(
    currentValue: number,
    min: number,
    max: number,
    step: number,
    onChange: (value: number) => void,
): HTMLElement {
    const container = document.createElement("div");
    container.style.cssText = "display: flex; align-items: center; gap: 10px;";
    const input = document.createElement("input");
    input.type = "range";
    input.min = String(min);
    input.max = String(max);
    input.step = String(step);
    input.value = String(currentValue);
    input.style.cssText = "width: 140px; accent-color: var(--tl-accent); cursor: pointer;";
    const label = document.createElement("span");
    label.textContent = String(currentValue);
    label.style.cssText = "min-width: 28px; text-align: right; font-size: 13px; color: var(--tl-text);";
    input.addEventListener("input", () => {
        const value = parseInt(input.value, 10);
        label.textContent = String(value);
        onChange(value);
    });
    container.appendChild(input);
    container.appendChild(label);
    return container;
}

function createNumberInput(
    currentValue: number,
    onChange: (value: number) => void,
    minWidth = "86px",
): HTMLElement {
    const input = document.createElement("input");
    input.type = "number";
    input.value = String(currentValue);
    input.style.cssText = `
        padding: 7px 10px;
        border: 1px solid var(--tl-control-border);
        border-radius: 6px;
        min-width: ${minWidth};
        background-color: var(--tl-control-bg);
        color: var(--tl-text);
        font-size: 13px;
        outline: none;
        box-sizing: border-box;
    `;
    input.addEventListener("change", () => onChange(parseInt(input.value, 10)));
    return input;
}

function createSwitch(checked: boolean, onChange: (value: boolean) => void): HTMLElement {
    const label = document.createElement("label");
    label.style.cssText =
        "position: relative; display: inline-block; width: 42px; height: 24px; cursor: pointer;";
    const input = document.createElement("input");
    input.type = "checkbox";
    input.checked = checked;
    input.style.cssText = "opacity: 0; width: 0; height: 0; position: absolute;";
    const slider = document.createElement("span");
    slider.style.cssText =
        "position: absolute; inset: 0; border-radius: 12px; transition: background-color .2s;";
    const dot = document.createElement("span");
    dot.style.cssText = `
        position: absolute; top: 3px; left: 3px; width: 18px; height: 18px;
        border-radius: 50%; background-color: #fff;
        box-shadow: 0 1px 3px rgba(0,0,0,.3); transition: transform .2s;
    `;
    slider.appendChild(dot);
    const update = () => {
        slider.style.backgroundColor = input.checked
            ? "var(--tl-accent)"
            : "var(--tl-switch-off)";
        dot.style.transform = input.checked ? "translateX(18px)" : "translateX(0)";
    };
    input.addEventListener("change", () => {
        update();
        onChange(input.checked);
    });
    update();
    label.appendChild(input);
    label.appendChild(slider);
    return label;
}

function createColorPicker(currentColor: number, onChange: (value: number) => void): HTMLElement {
    const container = document.createElement("div");
    container.style.cssText = "display: flex; align-items: center;";
    const alpha = (currentColor >>> 24) & 0xff;
    const r = (currentColor >>> 16) & 0xff;
    const g = (currentColor >>> 8) & 0xff;
    const b = currentColor & 0xff;

    const colorPicker = document.createElement("input");
    colorPicker.type = "color";
    colorPicker.value = `#${r.toString(16).padStart(2, "0")}${g
        .toString(16)
        .padStart(2, "0")}${b.toString(16).padStart(2, "0")}`;
    colorPicker.style.cssText =
        "width: 40px; height: 28px; border: none; border-radius: 6px; cursor: pointer; background: none; padding: 0;";

    const alphaLabel = document.createElement("span");
    alphaLabel.textContent = "透明度";
    alphaLabel.style.cssText = "margin: 0 6px 0 12px; font-size: 12px; color: var(--tl-sub-text);";

    const alphaInput = document.createElement("input");
    alphaInput.type = "number";
    alphaInput.min = "0";
    alphaInput.max = "255";
    alphaInput.value = String(alpha);
    alphaInput.style.cssText = `
        width: 62px; padding: 6px 8px; border: 1px solid var(--tl-control-border);
        border-radius: 6px; background-color: var(--tl-control-bg);
        color: var(--tl-text); font-size: 13px; outline: none; box-sizing: border-box;
    `;

    const updateColor = () => {
        const rgb = parseInt(colorPicker.value.substring(1), 16);
        const a = Math.max(0, Math.min(255, parseInt(alphaInput.value, 10) || 0));
        onChange(((a << 24) | rgb) >>> 0);
    };

    colorPicker.addEventListener("change", updateColor);
    alphaInput.addEventListener("change", updateColor);
    container.appendChild(colorPicker);
    container.appendChild(alphaLabel);
    container.appendChild(alphaInput);
    return container;
}

function createSectionTitle(title: string): HTMLElement {
    const heading = document.createElement("div");
    heading.textContent = title;
    heading.style.cssText = `
        font-size: 15px; font-weight: 600; color: var(--tl-text);
        margin: 20px 0 10px; padding-left: 10px;
        border-left: 3px solid var(--tl-accent); line-height: 1.3;
    `;
    return heading;
}

function buildContent(container: HTMLElement): void {
    const title = document.createElement("div");
    title.textContent = `FloatingLyrics 悬浮歌词设置 v${PLUGIN_VERSION}`;
    title.style.cssText = "font-size: 20px; font-weight: 700; color: var(--tl-text); margin: 0 0 6px;";
    container.appendChild(title);

    const statusBadge = document.createElement("span");
    statusBadge.textContent = "检测中...";
    statusBadge.style.cssText = "font-size: 12px; padding: 4px 10px; border-radius: 999px; background: var(--tl-control-bg); border: 1px solid var(--tl-control-border); color: var(--tl-sub-text);";

    const refreshStatus = async () => {
        const ok = await checkConnection();
        statusBadge.textContent = ok ? "已连接 FloatingLyrics.exe" : "未连接（请先启动 FloatingLyrics.exe）";
        statusBadge.style.color = ok ? "#52c41a" : "#ff7875";
    };
    void refreshStatus();

    const quickBtns = document.createElement("div");
    quickBtns.style.cssText = "display: flex; gap: 8px; flex-wrap: wrap;";
    quickBtns.appendChild(statusBadge);
    quickBtns.appendChild(createButton("刷新状态", () => void refreshStatus()));
    quickBtns.appendChild(createButton("显示/隐藏", () => sendWindowAction("toggle")));
    quickBtns.appendChild(createButton("重置位置", () => sendWindowAction("reset_position")));

    container.appendChild(createSectionTitle("悬浮窗控制"));
    container.appendChild(
        createRow("连接状态与快捷操作", "通过本地 127.0.0.1:47321 与 FloatingLyrics.exe 实时同步歌词", quickBtns),
    );
    container.appendChild(
        createRow("锁定（鼠标穿透）", "锁定后点击直接穿透到下层窗口，可在系统托盘双击解锁", createSwitch(config.locked, (v) => {
            config.locked = v;
        })),
    );
    container.appendChild(
        createRow("置顶显示", "悬浮窗始终位于其他窗口之上", createSwitch(config.always_on_top, (v) => {
            config.always_on_top = v;
        })),
    );
    container.appendChild(
        createRow("显示背景卡片", "关闭后仅在鼠标悬停（未锁定）时显示半透明背景", createSwitch(config.show_background, (v) => {
            config.show_background = v;
        })),
    );
    container.appendChild(
        createRow("背景颜色与透明度", "悬浮窗背景底色（开启背景卡片时生效）", createColorPicker(config.bg_color, (v) => {
            config.bg_color = v;
        })),
    );
    container.appendChild(
        createRow("背景圆角", "悬浮窗四角圆角半径（像素）", createSlider(config.bg_radius, 0, 48, 1, (v) => {
            config.bg_radius = v;
        })),
    );
    container.appendChild(
        createRow("文字阴影", "为歌词添加柔和阴影，在亮色壁纸上更清晰", createSwitch(config.text_shadow, (v) => {
            config.text_shadow = v;
        })),
    );

    // 通用歌词设置
    const fontSelect = createSelect(
        getCachedFonts() ?? getDefaultFonts(),
        config.font_family,
        (value) => {
            config.font_family = value;
        },
        "220px",
    );
    getInstalledFonts().then((fonts) => fillFontSelect(fontSelect, fonts));

    container.appendChild(createSectionTitle("通用歌词设置"));
    container.appendChild(createRow("字体", "歌词文本使用的系统字体家族", fontSelect));
    container.appendChild(
        createRow("行间距", "主歌词与副歌词之间的间距", createSlider(config.line_spacing, -10, 30, 1, (v) => {
            config.line_spacing = v;
        })),
    );
    container.appendChild(
        createRow(
            "歌词高亮效果",
            "无 / 渐变覆盖 / 描边高亮 / 放大阴影",
            createSelect(
                {
                    [KARAOKE_EFFECT.NONE]: "无",
                    [KARAOKE_EFFECT.GRADIENT_COVER]: "渐变覆盖",
                    [KARAOKE_EFFECT.OUTLINE_CHARACTER]: "描边高亮（逐字式）",
                    [KARAOKE_EFFECT.OUTLINE_COVER]: "描边高亮（覆盖式）",
                    [KARAOKE_EFFECT.SCALE_SHADOW_CHARACTER]: "放大阴影（逐字式）",
                    [KARAOKE_EFFECT.SCALE_SHADOW_COVER]: "放大阴影（覆盖式）",
                },
                config.karaoke_effect,
                (v) => {
                    config.karaoke_effect = parseInt(v, 10);
                },
            ),
        ),
    );

    // 主要 / 次要歌词设置
    const weightOptions = {
        [DWRITE_FONT_WEIGHT.THIN]: "极细",
        [DWRITE_FONT_WEIGHT.EXTRA_LIGHT]: "特细",
        [DWRITE_FONT_WEIGHT.LIGHT]: "细体",
        [DWRITE_FONT_WEIGHT.NORMAL]: "正常",
        [DWRITE_FONT_WEIGHT.MEDIUM]: "中等",
        [DWRITE_FONT_WEIGHT.SEMI_BOLD]: "半粗",
        [DWRITE_FONT_WEIGHT.BOLD]: "粗体",
        [DWRITE_FONT_WEIGHT.EXTRA_BOLD]: "特粗",
        [DWRITE_FONT_WEIGHT.BLACK]: "超粗",
    };
    const slopeOptions = {
        [DWRITE_FONT_STYLE.NORMAL]: "正常",
        [DWRITE_FONT_STYLE.ITALIC]: "斜体",
        [DWRITE_FONT_STYLE.OBLIQUE]: "强制倾斜",
    };
    const alignOptions = {
        [DWRITE_TEXT_ALIGNMENT.LEADING]: "左对齐",
        [DWRITE_TEXT_ALIGNMENT.CENTER]: "居中",
        [DWRITE_TEXT_ALIGNMENT.TRAILING]: "右对齐",
    };

    const cols = document.createElement("div");
    cols.style.cssText = "display: flex; gap: 16px; align-items: flex-start; flex-wrap: wrap;";

    const primaryCol = document.createElement("div");
    primaryCol.style.cssText = "flex: 1 1 380px; min-width: 0;";
    primaryCol.appendChild(createSectionTitle("主要歌词"));
    primaryCol.appendChild(createRow("颜色", "颜色与不透明度", createColorPicker(config.color_primary, (v) => { config.color_primary = v; })));
    primaryCol.appendChild(createRow("字号", "像素", createNumberInput(config.size_primary, (v) => { config.size_primary = v; })));
    primaryCol.appendChild(createRow("粗细", "笔画粗细", createSelect(weightOptions, config.weight_primary, (v) => { config.weight_primary = parseInt(v, 10); })));
    primaryCol.appendChild(createRow("样式", "正常 / 斜体", createSelect(slopeOptions, config.slope_primary, (v) => { config.slope_primary = parseInt(v, 10); })));
    primaryCol.appendChild(createRow("下划线", "添加下划线", createSwitch(config.underline_primary, (v) => { config.underline_primary = v; })));
    primaryCol.appendChild(createRow("删除线", "添加删除线", createSwitch(config.strikethrough_primary, (v) => { config.strikethrough_primary = v; })));
    primaryCol.appendChild(createRow("对齐", "水平对齐方向", createSelect(alignOptions, config.align_primary, (v) => { config.align_primary = parseInt(v, 10); })));

    const secondaryCol = document.createElement("div");
    secondaryCol.style.cssText = "flex: 1 1 380px; min-width: 0;";
    secondaryCol.appendChild(createSectionTitle("次要歌词（翻译 / 下一句）"));
    secondaryCol.appendChild(createRow("颜色", "颜色与不透明度", createColorPicker(config.color_secondary, (v) => { config.color_secondary = v; })));
    secondaryCol.appendChild(createRow("字号", "像素", createNumberInput(config.size_secondary, (v) => { config.size_secondary = v; })));
    secondaryCol.appendChild(createRow("粗细", "笔画粗细", createSelect(weightOptions, config.weight_secondary, (v) => { config.weight_secondary = parseInt(v, 10); })));
    secondaryCol.appendChild(createRow("样式", "正常 / 斜体", createSelect(slopeOptions, config.slope_secondary, (v) => { config.slope_secondary = parseInt(v, 10); })));
    secondaryCol.appendChild(createRow("下划线", "添加下划线", createSwitch(config.underline_secondary, (v) => { config.underline_secondary = v; })));
    secondaryCol.appendChild(createRow("删除线", "添加删除线", createSwitch(config.strikethrough_secondary, (v) => { config.strikethrough_secondary = v; })));
    secondaryCol.appendChild(createRow("对齐", "水平对齐方向", createSelect(alignOptions, config.align_secondary, (v) => { config.align_secondary = parseInt(v, 10); })));

    cols.appendChild(primaryCol);
    cols.appendChild(secondaryCol);
    container.appendChild(cols);

    const resetBtn = createButton("重置为默认设置", () => {
        for (const key of Object.keys(DEFAULT_CONFIG) as (keyof PluginConfig)[]) {
            (config as any)[key] = DEFAULT_CONFIG[key];
        }
        updateConfig();
        container.replaceChildren();
        void applySystemTheme(container);
        buildContent(container);
    });
    resetBtn.style.marginTop = "16px";
    container.appendChild(resetBtn);
}

export function createConfigView(): HTMLElement {
    const container = document.createElement("div");
    container.style.cssText = "padding: 16px 20px 28px; box-sizing: border-box; font-family: inherit;";
    void applySystemTheme(container);
    buildContent(container);
    return container;
}
