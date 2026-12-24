import { create } from 'zustand';
import {
  buildMatchViewModel,
  canonicalUnitId,
  createDefaultCustomLayout,
  DEFAULT_EFFECT_SETTINGS,
  MatchRoster,
  normalizeEffectSettings,
  parseUnitCat,
  type MatchViewModel,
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
  model: MatchViewModel | null;
  matchRevision: number;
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
  triggerDemoEffect: (kind: 'count' | 'hero-ko' | 'queue-finish') => void;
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
  cursor_indicator: true,
  cursor_only_when_covered: true,
  show_wait_hint: true,
  hide_queue_on_menu: true,
  enable_unit_effects: true,
  effect_settings: { ...DEFAULT_EFFECT_SETTINGS },
  custom_layout: createDefaultCustomLayout(),
  hidden_count_mode: 'keep',
  unit_priority: ['hero', 'one', 'cnt'],
  pinned_units: [],
  hidden_units: [],
  hidden_tags: [],
  unit_icon_overrides: {},
  super_priority: [],
  hidden_supers: []
};

const DELTA_RETRIGGER_MS = 350;

function isHeroUnit(rawId: string, catalog: UnitCatalog | null): boolean {
  if (!catalog) return false;
  const id = canonicalUnitId(rawId);
  if (catalog.heroes.includes(id)) return true;
  return parseUnitCat(catalog.cats[id]).tags.includes('hero');
}

export const useOverlayStore = create<OverlayStoreState>((set, get) => {
  const roster = new MatchRoster();
  return {
  snapshot: null,
  model: null,
  matchRevision: 0,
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
    const previous = state.snapshot;
    const sameMatch = Boolean(previous?.ok && snap.ok && previous.pid === snap.pid && snap.frame >= previous.frame &&
      (previous.match_id || snap.match_id
        ? previous.match_id === snap.match_id
        : (previous.map_file || previous.map) === (snap.map_file || snap.map)));
    if (!sameMatch) roster.reset();
    const model = buildMatchViewModel(snap, roster);
    if (sameMatch && previous?.frame === snap.frame) {
      set({ snapshot: snap, model, lastReceivedAt: now });
      return;
    }
    const previousPlayers = new Map((previous?.players ?? []).map(p => [p.index, p]));
    const livePlayers = new Set<number>();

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

    const eff = normalizeEffectSettings(state.control.effect_settings, state.control.enable_unit_effects);
    const deltaMs = eff.count_delta_scale > 0 ? Math.max(250, eff.count_delta_ms + 30) : 0;
    const heroKoMs = eff.hero_ko_ms;
    const finishFlashMs = eff.queue_finish_enabled && eff.queue_finish_intensity > 0 ? Math.max(300, eff.queue_finish_ms + 20) : 0;

    for (const p of snap.players ?? []) {
      if (p.is_observer_house) continue;
      const previousPlayer = previousPlayers.get(p.index);
      const samePlayer = previousPlayer && previousPlayer.uiname === p.uiname && previousPlayer.name === p.name;
      if (samePlayer) livePlayers.add(p.index);
      const alive = !p.flags?.defeated && !p.flags?.gameover;

      for (const u of p.unit_types ?? []) {
        const key = `${p.index}:${u.id}`;
        nextCounts[key] = u.count;
        const previousCount = prev[key] ?? 0;
        if (sameMatch && samePlayer && deltaMs > 0 && u.count !== previousCount) {
          const dir: 'inc' | 'dec' = u.count > previousCount ? 'inc' : 'dec';
          const oldMark = state.unitDeltas[key];
          const keepAnim =
            oldMark && oldMark.dir === dir && now - oldMark.animAt < DELTA_RETRIGGER_MS;
          nextDeltas[key] = keepAnim
            ? { dir, until: now + deltaMs, seq: oldMark.seq, animAt: oldMark.animAt }
            : { dir, until: now + deltaMs, seq: (oldMark?.seq ?? 0) + 1, animAt: now };
        }
        if (alive && u.count > 0 && isHeroUnit(u.id, catalog)) {
          nextHeroes[key] = { playerIndex: p.index, unit: u };
          delete nextDying[key];
        }
      }

      if (sameMatch && samePlayer) {
        for (const unit of previousPlayer.unit_types ?? []) {
          const key = `${p.index}:${unit.id}`;
          if (nextCounts[key] === undefined) delete nextDeltas[key];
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

    // 英雄从场上消失 -> 快速阵亡残影（时长由 effect_settings.hero_ko_ms 控制）
    if (sameMatch) {
      if (heroKoMs > 0) {
        for (const [key, entry] of Object.entries(prevHeroes)) {
          if (livePlayers.has(entry.playerIndex) && !nextHeroes[key] && !nextDying[key]) {
            nextDying[key] = { playerIndex: entry.playerIndex, unit: { ...entry.unit, count: 0 }, until: now + heroKoMs };
          }
        }
      }
      if (finishFlashMs > 0) {
        // 建造通道完工扫光：
        // 1) 建筑/防御会停在 100% 待放置：观测到从 <100% 进入 100% 触发一次；
        // 2) 步兵/载具/飞机/海军与 Mock 源完工当帧直接清空或切下个队列：从 [78%, 100%) 消失/切项/大幅回落同样触发
        for (const [qKey, curQ] of Object.entries(nextQueues)) {
          const playerIndex = Number(qKey.split(':', 1)[0]);
          const oldQ = prevQueues[qKey];
          if (livePlayers.has(playerIndex) && curQ.pct === 100 && oldQ?.id === curQ.id && oldQ.pct < 100) {
            nextFinished[qKey] = now + finishFlashMs;
          }
        }
        for (const [qKey, oldQ] of Object.entries(prevQueues)) {
          if (nextFinished[qKey]) continue;
          const playerIndex = Number(qKey.split(':', 1)[0]);
          if (!livePlayers.has(playerIndex)) continue;
          const curQ = nextQueues[qKey];
          const rolledOver =
            oldQ.pct >= 78 &&
            oldQ.pct < 100 &&
            (!curQ || curQ.id !== oldQ.id || curQ.pct < oldQ.pct - 40);
          if (rolledOver) {
            nextFinished[qKey] = now + finishFlashMs;
          }
        }
      }
    }

    set({
      snapshot: snap,
      model,
      matchRevision: state.matchRevision + (!sameMatch && (snap.ok || previous?.ok) ? 1 : 0),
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
    const unitDeltas = Object.fromEntries(Object.entries(state.unitDeltas).filter(([, mark]) => mark.until > now));
    changed = Object.keys(unitDeltas).length !== Object.keys(state.unitDeltas).length;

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
      set({ unitDeltas, dyingHeroes: nextDying, finishedQueues: nextFinished });
    }
  },

  setConnected: (connected) => set(connected ? { connected } : { connected, cursor: { on: false, x: 0, y: 0 } }),
  setControl: (control) => set({ control: { ...DEFAULT_CONTROL, ...control } }),
  setCursor: (cursor) => set({ cursor }),
  setCatalogs: (unitCatalog, superCatalog) => set({ unitCatalog, superCatalog }),

  triggerDemoEffect: (kind) => {
    const now = Date.now();
    const state = get();
    const snap = state.snapshot;
    if (!snap?.players?.length) return;
    const eff = normalizeEffectSettings(state.control.effect_settings, state.control.enable_unit_effects);

    if (kind === 'count') {
      const dur = Math.max(260, eff.count_delta_ms + 40);
      const nextDeltas = { ...state.unitDeltas };
      snap.players.forEach(p => {
        p.unit_types.slice(0, 4).forEach((u, idx) => {
          const key = `${p.index}:${u.id}`;
          const prev = nextDeltas[key];
          nextDeltas[key] = {
            dir: idx % 2 === 0 ? 'inc' : 'dec',
            until: now + dur,
            seq: (prev?.seq ?? 0) + 1,
            animAt: now
          };
        });
      });
      set({ unitDeltas: nextDeltas });
    } else if (kind === 'hero-ko') {
      const dur = Math.max(300, eff.hero_ko_ms || 750);
      const nextDying = { ...state.dyingHeroes };
      const firstPlayer = snap.players[0];
      if (firstPlayer) {
        const hero =
          firstPlayer.unit_types.find(u => isHeroUnit(u.id, state.unitCatalog)) ??
          firstPlayer.unit_types[0] ??
          { id: 'TANY', count: 0, hp: 0, maxhp: 400, veterancy: 2 };
        nextDying[`${firstPlayer.index}:__demo_ko_${hero.id}`] = {
          playerIndex: firstPlayer.index,
          unit: { ...hero, id: hero.id === 'TANY' ? 'BORIS' : 'TANY', count: 0 },
          until: now + dur
        };
      }
      set({ dyingHeroes: nextDying });
    } else if (kind === 'queue-finish') {
      const dur = Math.max(320, eff.queue_finish_ms + 30);
      const nextFinished = { ...state.finishedQueues };
      snap.players.forEach(p => {
        for (const [chKey, q] of Object.entries(p.queues ?? {})) {
          if (q?.id) nextFinished[`${p.index}:${chKey}`] = now + dur;
        }
      });
      set({ finishedQueues: nextFinished });
    }
  }
  };
});
