import { create } from 'zustand';
import {
  parseUnitCat,
  type ControlState,
  type CursorPoint,
  type HudSnapshot,
  type SuperCatalog,
  type UnitCatalog,
  type UnitCountItem
} from '@mo-hud/shared';

export interface UnitDeltaMark {
  dir: 'inc' | 'dec';
  until: number;
  /** 动画触发序号：350ms 内同向连跳保持同序号不抽搐，超过间隔或换向再递增 */
  seq: number;
  animAt: number;
}

export interface DyingHeroEntry {
  playerIndex: number;
  unit: UnitCountItem;
  until: number;
}

export interface OverlayStoreState {
  snapshot: HudSnapshot | null;
  lastReceivedAt: number;
  connected: boolean;
  control: ControlState;
  cursor: CursorPoint;
  unitCatalog: UnitCatalog | null;
  superCatalog: SuperCatalog | null;
  /** 记录每个玩家各单位上一次数量 */
  prevUnitCounts: Record<string, number>;
  /** 记录上次各玩家在场英雄快照，用于阵亡快速残影（0.75s，无播报） */
  prevHeroes: Record<string, { playerIndex: number; unit: UnitCountItem }>;
  /** 记录上次建造队列状态，用于完工轻扫光 */
  prevQueueHeads: Record<string, { id: string; pct: number }>;
  /** 兼容保留字段 */
  spawnPulseUntil: Record<string, number>;
  /** 仅右下角数字增减微动效标记 */
  unitDeltas: Record<string, UnitDeltaMark>;
  /** 英雄阵亡快速残影（750ms 内自动清除） */
  dyingHeroes: Record<string, DyingHeroEntry>;
  /** 生产通道完工扫光标记（650ms 内自动清除） */
  finishedQueues: Record<string, number>;

  setSnapshot: (snap: HudSnapshot) => void;
  setConnected: (ok: boolean) => void;
  setControl: (ctrl: ControlState) => void;
  setCursor: (pt: CursorPoint) => void;
  setCatalogs: (units: UnitCatalog, supers: SuperCatalog) => void;
  pruneExpiredEffects: () => void;
}

const DEFAULT_CONTROL: ControlState = {
  show_score: true,
  show_units: true,
  show_queues: true,
  show_supers: true,
  observer_gate: false,
  match_name: 'MO 3.3.6 邀请赛',
  score_l: 0,
  score_r: 0,
  mode_label: '',
  layout_id: 'esports-wing',
  yield_top_left: false,
  auto_hide_on_blur: true,
  cursor_indicator: false,
  cursor_only_when_covered: true,
  show_wait_hint: true,
  hide_queue_on_menu: true,
  enable_unit_effects: true,
  hidden_count_mode: 'keep',
  unit_priority: ['hero', 'one', 'cnt'],
  pinned_units: [],
  hidden_units: [],
  hidden_tags: [],
  unit_icon_overrides: {},
  super_priority: [],
  hidden_supers: []
};

const DELTA_MS = 550;
const DELTA_RETRIGGER_MS = 350;
const HERO_KO_MS = 750;
const FINISH_FLASH_MS = 680;

function isHeroUnit(id: string, catalog: UnitCatalog | null): boolean {
  if (!catalog) return false;
  if (catalog.heroes.includes(id)) return true;
  return parseUnitCat(catalog.cats[id]).tags.includes('hero');
}

export const useOverlayStore = create<OverlayStoreState>((set, get) => ({
  snapshot: null,
  lastReceivedAt: 0,
  connected: false,
  control: DEFAULT_CONTROL,
  cursor: { on: false, x: 0, y: 0 },
  unitCatalog: null,
  superCatalog: null,
  prevUnitCounts: {},
  prevHeroes: {},
  prevQueueHeads: {},
  spawnPulseUntil: {},
  unitDeltas: {},
  dyingHeroes: {},
  finishedQueues: {},

  setSnapshot: (snap) => {
    const now = Date.now();
    const state = get();
    const prev = state.prevUnitCounts;
    const prevHeroes = state.prevHeroes;
    const prevQueues = state.prevQueueHeads;
    const catalog = state.unitCatalog;
    const sameMatch = Boolean(
      state.snapshot?.ok &&
      snap.ok &&
      state.snapshot.frame <= snap.frame + 15 &&
      state.snapshot.map === snap.map
    );

    const nextCounts: Record<string, number> = {};
    const nextHeroes: Record<string, { playerIndex: number; unit: UnitCountItem }> = {};
    const nextQueues: Record<string, { id: string; pct: number }> = {};
    const nextDeltas: Record<string, UnitDeltaMark> = {};
    const nextDying: Record<string, DyingHeroEntry> = {};
    const nextFinished: Record<string, number> = {};

    if (sameMatch) {
      for (const [k, v] of Object.entries(state.unitDeltas)) {
        if (v.until > now) nextDeltas[k] = v;
      }
      for (const [k, v] of Object.entries(state.dyingHeroes)) {
        if (v.until > now) nextDying[k] = v;
      }
      for (const [k, until] of Object.entries(state.finishedQueues)) {
        if (until > now) nextFinished[k] = until;
      }
    }

    for (const p of snap.players ?? []) {
      const alive = !p.flags?.defeated && !p.flags?.gameover;

      for (const u of p.unit_types ?? []) {
        const key = `${p.index}:${u.id}`;
        nextCounts[key] = u.count;
        if (sameMatch && prev[key] !== undefined && u.count !== prev[key]) {
          const dir: 'inc' | 'dec' = u.count > prev[key] ? 'inc' : 'dec';
          const oldMark = state.unitDeltas[key];
          const keepAnim =
            oldMark && oldMark.dir === dir && now - oldMark.animAt < DELTA_RETRIGGER_MS;
          nextDeltas[key] = keepAnim
            ? { dir, until: now + DELTA_MS, seq: oldMark.seq, animAt: oldMark.animAt }
            : { dir, until: now + DELTA_MS, seq: (oldMark?.seq ?? 0) + 1, animAt: now };
        }
        if (alive && u.count > 0 && isHeroUnit(u.id, catalog)) {
          nextHeroes[key] = { playerIndex: p.index, unit: u };
          delete nextDying[key];
        }
      }

      if (alive && p.queues) {
        for (const [chKey, q] of Object.entries(p.queues)) {
          if (!q?.id) continue;
          const qKey = `${p.index}:${chKey}`;
          nextQueues[qKey] = { id: q.id, pct: q.pct ?? 0 };
        }
      }
    }

    // 英雄从场上消失 -> 快速 750ms 阵亡残影（干脆不拖沓、零播报）
    if (sameMatch) {
      for (const [key, entry] of Object.entries(prevHeroes)) {
        if (!nextHeroes[key] && !nextDying[key]) {
          nextDying[key] = { playerIndex: entry.playerIndex, unit: { ...entry.unit, count: 0 }, until: now + HERO_KO_MS };
        }
      }
      // 建造通道进度从 >=72% 完工消失或切回低进度 -> 触发轻盈完工微光
      for (const [qKey, oldQ] of Object.entries(prevQueues)) {
        const curQ = nextQueues[qKey];
        const finished = oldQ.pct >= 72 && (!curQ || curQ.id !== oldQ.id || curQ.pct < oldQ.pct - 40);
        if (finished) {
          nextFinished[qKey] = now + FINISH_FLASH_MS;
        }
      }
    }

    set({
      snapshot: snap,
      lastReceivedAt: now,
      prevUnitCounts: nextCounts,
      prevHeroes: nextHeroes,
      prevQueueHeads: nextQueues,
      unitDeltas: nextDeltas,
      dyingHeroes: nextDying,
      finishedQueues: nextFinished
    });
  },

  pruneExpiredEffects: () => {
    const now = Date.now();
    const state = get();
    let changed = false;

    const nextDying: Record<string, DyingHeroEntry> = {};
    for (const [k, v] of Object.entries(state.dyingHeroes)) {
      if (v.until > now) nextDying[k] = v;
      else changed = true;
    }

    const nextFinished: Record<string, number> = {};
    for (const [k, until] of Object.entries(state.finishedQueues)) {
      if (until > now) nextFinished[k] = until;
      else changed = true;
    }

    if (changed) {
      set({ dyingHeroes: nextDying, finishedQueues: nextFinished });
    }
  },

  setConnected: (connected) => set({ connected }),
  setControl: (control) => set({ control: { ...DEFAULT_CONTROL, ...control } }),
  setCursor: (cursor) => set({ cursor }),
  setCatalogs: (unitCatalog, superCatalog) => set({ unitCatalog, superCatalog })
}));
