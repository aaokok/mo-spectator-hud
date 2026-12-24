export interface MenuSignals {
  dialogs: number;
  owner_draw: number;
}

export interface MatchOptions {
  money: number;
  speed: number;
  ai: number;
  ai_diff: number;
  shortgame: number;
  stolen_tech: boolean;
}

export interface ObserverInfo {
  is_observer: boolean;
  observer_mode: number;
}

export interface ScreenLayout {
  valid: boolean;
  width: number;
  height: number;
  windowed: boolean;
  canvas_verified?: boolean;
  sidebar_side: number;
  view_rect: [number, number, number, number];
  sidebar_rect: [number, number, number, number];
  window_rect: [number, number, number, number];
  sidebar_surface: [number, number];
  radar_rect: [number, number, number, number];
  radar_view_rect: [number, number, number, number];
  radar_scale: number;
}

export interface PlayerFlags {
  win: number;
  lose: number;
  defeated: number;
  gameover: number;
  resigned: number;
  gaveup: number;
  lostconn: number;
}

export interface InfiltrationState {
  side0: number;
  side1: number;
  side2: number;
  barracks: number;
  war_factory: number;
  stolen_tech: number;
  stolen_tech_ok: boolean;
}

export interface QueueChannel {
  id: string;
  pct: number;
  suspended: boolean;
  next: string[];
}

export interface SuperWeaponState {
  id: string;
  pct: number;
  ready: boolean;
  suspended: boolean;
  total: number;
  left: number;
  remaining_sec?: number | null;
  drain: number;
  drain_total: number;
  manual: boolean;
  hidden: boolean;
}

export interface UnitCountItem {
  id: string;
  count: number;
  hp: number;
  maxhp: number;
  veterancy: number;
}

export interface PlayerSnapshot {
  slot: number;
  index: number;
  name: string;
  uiname: string;
  faction: string;
  country: string;
  side: number;
  ai_diff: number;
  color: [number, number, number];
  team: number;
  allies_mask: number;
  human: boolean;
  in_control: boolean;
  is_observer_house: boolean;
  cash: number;
  spent: number;
  harvested: number;
  stolen: number;
  storage: number;
  power: [number, number, number];
  kills: number;
  kills_units: number;
  kills_buildings: number;
  lost: number;
  lost_units: number;
  lost_buildings: number;
  score: number;
  spawn: number;
  flags: PlayerFlags;
  infiltration: InfiltrationState;
  supers: SuperWeaponState[];
  queues: Record<string, QueueChannel>;
  unit_types: UnitCountItem[];
}

export interface HudSnapshot {
  schema: number;
  ok: boolean;
  pid: number;
  ts: number;
  phase: 'no_client' | 'lobby' | 'loading' | 'match' | 'post_match' | string;
  client_running: boolean;
  frame: number;
  match_id?: string | null;
  elapsed_sec: number;
  paused: boolean;
  menu_open: boolean;
  menu: MenuSignals;
  game_mode: number;
  players_in_session: number;
  players_max: number;
  out_of_sync: boolean;
  map: string;
  map_uiname: string;
  map_file: string;
  session_file: string;
  options: MatchOptions;
  observer: ObserverInfo;
  uagg_dropped: number;
  uagg_skipped: number;
  screen: ScreenLayout;
  node_names: string[];
  players: PlayerSnapshot[];
}

export type CustomWidgetId =
  | 'top-scoreboard'
  | 'match-score-center'
  | 'cash-left'
  | 'cash-right'
  | 'power-left'
  | 'power-right'
  | 'unit-rail-left'
  | 'unit-rail-right'
  | 'super-bar-left'
  | 'super-bar-right'
  | 'build-queue';

export type WidgetAnchor =
  | 'top-left'
  | 'top-center'
  | 'top-right'
  | 'bottom-left'
  | 'bottom-center'
  | 'bottom-right'
  | 'game-sidebar';

export type WidgetDock = 'free' | 'bottom-bar' | 'game-sidebar';
export type WidgetOrientation = 'auto' | 'vertical' | 'horizontal';
export type WidgetVariantChoice = 'inherit' | 'wing' | 'floating' | 'classic';
export type EffectPresetId = 'off' | 'subtle' | 'vivid' | 'custom';

export interface CustomWidgetPlacement {
  id: CustomWidgetId;
  anchor: WidgetAnchor;
  dock: WidgetDock;
  x: number;
  y: number;
  w: number;
  h: number;
  scale: number;
  orientation: WidgetOrientation;
  variant: WidgetVariantChoice;
  /** 每位选手最多显示数量（0 或省略 = 自动按框体尺寸填满；1~36 = 手动上限） */
  max_items?: number;
  /** 手动指定列数（0 或省略 = 自动；1~12） */
  grid_cols?: number;
  /** 手动指定行数（0 或省略 = 自动；1~12，下边栏默认 2 行） */
  grid_rows?: number;
  /** 超出上限时是否显示 +N 溢出角标（默认 true） */
  show_overflow?: boolean;
}

export interface CustomLayoutConfig {
  schema_version: number;
  base_variant: 'wing' | 'floating' | 'classic';
  widgets: CustomWidgetPlacement[];
}

export interface HudEffectSettings {
  preset: EffectPresetId;
  hero_glow_intensity: number;
  hero_sheen_period_sec: number;
  hero_ko_ms: number;
  count_delta_scale: number;
  count_delta_ms: number;
  flip_enabled: boolean;
  flip_duration_ms: number;
  epic_glow_intensity: number;
  queue_finish_enabled: boolean;
  queue_finish_intensity: number;
  queue_finish_ms: number;
}

export interface ControlState {
  show_score: boolean;
  show_units: boolean;
  show_queues: boolean;
  show_supers: boolean;
  observer_gate: boolean;
  match_name: string;
  score_l: number;
  score_r: number;
  mode_label: string;
  layout_id: string;
  yield_top_left: boolean;
  auto_hide_on_blur: boolean;
  cursor_indicator: boolean;
  cursor_only_when_covered: boolean;
  show_wait_hint: boolean;
  hide_queue_on_menu: boolean;
  enable_unit_effects: boolean;
  effect_settings?: HudEffectSettings;
  custom_layout?: CustomLayoutConfig;
  hidden_count_mode: 'keep' | 'drop';
  unit_priority: string[];
  pinned_units: string[];
  hidden_units: string[];
  hidden_tags: string[];
  unit_icon_overrides: Record<string, string>;
  super_priority: string[];
  hidden_supers: string[];
}

export interface HotkeyConfig {
  enabled: boolean;
  toggle_visible: string;
  toggle_topmost: string;
  ok: boolean;
  error: string;
}

export interface AppStatus {
  version: string;
  port: number;
  feed_mode: 'real' | 'mock' | 'file' | string;
  mock_per_team: number;
  sample_interval_ms: number;
  overlay_visible: boolean;
  overlay_topmost: boolean;
  overlay_auto_hidden: boolean;
  game_attached: boolean;
  game_pid: number;
  hotkeys: HotkeyConfig;
  obs_url: string;
}

export interface EnvCheckItem {
  id: string;
  name: string;
  status: 'ok' | 'warn' | 'error' | 'info' | string;
  detail: string;
  hint: string;
}

export interface LogEntry {
  ts: string;
  level: string;
  message: string;
}

export interface UpdateCheckResult {
  ok: boolean;
  current_version: string;
  latest_version: string;
  has_update: boolean;
  url: string;
  published_at: string;
  notes: string;
  prerelease: boolean;
  cached: boolean;
  error: string;
}

export type DiagnosticsMode = 'off' | 'events' | 'full';

export interface DiagnosticsConfig {
  mode: DiagnosticsMode;
  periodic_interval_sec: number;
  full_interval_ms: number;
  ring_buffer_frames: number;
  max_match_files: number;
  max_capture_files: number;
  max_total_mb: number;
  max_match_file_mb: number;
  retention_days: number;
  log_match_summary: boolean;
}

export type DiagnosticsConfigPatch = Partial<DiagnosticsConfig>;

export interface DiagnosticSessionInfo {
  file_name: string;
  kind: 'match' | 'capture' | 'replay' | string;
  size_bytes: number;
  updated_at: string;
}

export interface DiagnosticsStatus {
  config: DiagnosticsConfig;
  active_match_file: string;
  recorded_frames: number;
  dropped_frames: number;
  ring_buffer_count: number;
  total_files: number;
  total_bytes: number;
  diagnostics_dir: string;
  sessions: DiagnosticSessionInfo[];
}

export interface DiagnosticCaptureRequest {
  note?: string;
  include_ring_buffer?: boolean;
  export_replay?: boolean;
}

export interface DiagnosticCaptureResult {
  ok: boolean;
  capture_file: string;
  replay_file: string;
  frame_count: number;
  message: string;
}

export interface CursorPoint {
  on: boolean;
  x: number;
  y: number;
}

export interface UiRect {
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface UnitCatalog {
  base: Record<string, string>;
  alt: Record<string, string>;
  sync: Record<string, string>;
  cats: Record<string, string>;
  heroes: string[];
}

export interface SuperCatalogItem {
  id: string;
  name: string;
  uiname: string;
  cost: number;
  power: boolean;
  hidden: boolean;
  recharge: string;
  icon: string;
}

export interface SuperCatalog {
  items: SuperCatalogItem[];
  cond: Record<string, [number, number]>;
}

export interface HudLayoutOption {
  id: string;
  name: string;
  description: string;
  reserved?: boolean;
}

export const HUD_LAYOUT_OPTIONS: readonly HudLayoutOption[] = [
  {
    id: 'esports-wing',
    name: '现代赛事翼形（方案 A · 默认）',
    description: '居中悬浮半透翼形顶栏 + 选手专属底色条 + 清晰侧栏 + 空闲队列降噪'
  },
  {
    id: 'crisp-floating',
    name: '轻透清晰悬浮（方案 C）',
    description: '三段镂空悬浮顶栏 + 轻透清晰边界侧栏 + 仅显示活跃建造队列，视野遮挡最低'
  },
  {
    id: 'esports-classic',
    name: '经典通栏布局（原版）',
    description: '传统 88px 顶栏 + 标准双侧单位栏 + 固定 6 槽生产队列'
  },
  {
    id: 'custom',
    name: '自定义画布布局',
    description: '按个人偏好自由增删、拖拽摆放组件（含底部横排停靠区）并微调特效强度'
  }
];
