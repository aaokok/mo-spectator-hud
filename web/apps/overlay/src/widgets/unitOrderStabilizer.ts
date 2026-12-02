import type { UnitCountItem } from '@mo-hud/shared';

export interface StabilizerConfig {
  /** 滑动统计时间窗（ms），用于识别平时发育 vs 战斗交火 */
  activityWindowMs: number;
  /** 窗口内变动次数达到该阈值 -> 进入战斗模式 */
  combatEventThreshold: number;
  /** 窗口内减员事件次数达到该阈值 -> 进入战斗模式 */
  combatLossEventThreshold: number;
  /** 单次快照净减员数达到该阈值 -> 直接进入战斗模式 */
  combatBurstLossThreshold: number;
  /** 停火后保持战斗稳态的缓冲时长（ms） */
  combatHoldMs: number;
  /** 平时发育期重排冷却（ms） */
  calmCooldownMs: number;
  /** 战斗交火期重排冷却（ms） */
  combatCooldownMs: number;
  /** 战斗期同档相邻兵种允许超车的最小数量差 */
  combatHysteresisDelta: number;
}

export const DEFAULT_STABILIZER_CONFIG: StabilizerConfig = {
  activityWindowMs: 2500,
  combatEventThreshold: 3,
  combatLossEventThreshold: 2,
  combatBurstLossThreshold: 2,
  combatHoldMs: 2000,
  calmCooldownMs: 800,
  combatCooldownMs: 2000,
  combatHysteresisDelta: 2
};

interface ActivityEvent {
  at: number;
  loss: number;
}

interface PlayerStabilityState {
  order: string[];
  counts: Map<string, number>;
  events: ActivityEvent[];
  combatUntil: number;
  lastReorderAt: number;
  configSig: string;
}

export interface StabilizeOptions {
  /** 高优先级单位 ID（如英雄、手动置顶），变动时不受冷却压制 */
  priorityIds: ReadonlySet<string>;
  /** 排序规则签名，控制台改规则时立即刷新排位 */
  configSig: string;
  /** 当前时间戳（ms），便于测试注入 */
  now?: number;
}

/**
 * 单位排位自适应稳定器（纯逻辑、高内聚低耦合）：
 * - 按玩家独立追踪近期变动烈度，自动区分“平时发育”与“战斗交火”
 * - 平时模式短冷却、差 1 即可换位，跟手自然
 * - 战斗模式长冷却 + 超车迟滞门槛，大幅减少团战洗牌抖动
 */
export class UnitOrderStabilizer {
  private readonly cfg: StabilizerConfig;
  private readonly states = new Map<string, PlayerStabilityState>();

  constructor(config?: Partial<StabilizerConfig>) {
    this.cfg = { ...DEFAULT_STABILIZER_CONFIG, ...config };
  }

  reset(playerKey?: string): void {
    if (playerKey !== undefined) {
      this.states.delete(playerKey);
    } else {
      this.states.clear();
    }
  }

  stabilize(
    playerKey: string,
    targetOrdered: UnitCountItem[],
    options: StabilizeOptions
  ): UnitCountItem[] {
    const now = options.now ?? Date.now();
    const { priorityIds, configSig } = options;

    const itemMap = new Map<string, UnitCountItem>();
    for (const u of targetOrdered) {
      itemMap.set(u.id, u);
    }

    const state = this.states.get(playerKey);
    // 首次出现、规则变更、或列表清空：直接对齐目标顺序
    if (!state || state.configSig !== configSig || targetOrdered.length === 0) {
      const freshCounts = new Map<string, number>();
      const freshOrder: string[] = [];
      for (const u of targetOrdered) {
        freshCounts.set(u.id, u.count);
        freshOrder.push(u.id);
      }
      this.states.set(playerKey, {
        order: freshOrder,
        counts: freshCounts,
        events: [],
        combatUntil: 0,
        lastReorderAt: now,
        configSig
      });
      return targetOrdered;
    }

    // 1. 统计本次快照的增减变动并写入滑动时间窗
    let maxSingleLoss = 0;
    const seen = new Set<string>();
    for (const u of targetOrdered) {
      seen.add(u.id);
      const prev = state.counts.get(u.id) ?? 0;
      if (u.count !== prev) {
        const loss = Math.max(0, prev - u.count);
        if (loss > maxSingleLoss) maxSingleLoss = loss;
        state.events.push({ at: now, loss });
      }
    }
    for (const [oldId, oldCnt] of state.counts.entries()) {
      if (!seen.has(oldId) && oldCnt > 0) {
        if (oldCnt > maxSingleLoss) maxSingleLoss = oldCnt;
        state.events.push({ at: now, loss: oldCnt });
      }
    }

    const windowStart = now - this.cfg.activityWindowMs;
    if (state.events.length > 0) {
      state.events = state.events.filter(e => e.at >= windowStart);
    }

    let lossEvents = 0;
    for (const e of state.events) {
      if (e.loss > 0) lossEvents++;
    }

    const triggerCombat =
      state.events.length >= this.cfg.combatEventThreshold ||
      lossEvents >= this.cfg.combatLossEventThreshold ||
      maxSingleLoss >= this.cfg.combatBurstLossThreshold;

    if (triggerCombat) {
      state.combatUntil = Math.max(state.combatUntil, now + this.cfg.combatHoldMs);
    }

    const inCombat = now < state.combatUntil;

    // 2. 更新最新数量快照
    state.counts.clear();
    for (const u of targetOrdered) {
      state.counts.set(u.id, u.count);
    }

    // 3. 检测高优先级（英雄/置顶）是否有变化：有变化则无视冷却立即归位
    const targetPrio = targetOrdered.filter(u => priorityIds.has(u.id)).map(u => u.id);
    const prevPrio = state.order.filter(id => itemMap.has(id) && priorityIds.has(id));
    const prioChanged =
      targetPrio.length !== prevPrio.length || targetPrio.some((id, idx) => id !== prevPrio[idx]);

    const cooldown = inCombat ? this.cfg.combatCooldownMs : this.cfg.calmCooldownMs;
    const canReorder = prioChanged || now - state.lastReorderAt >= cooldown;

    // 先构建“保序基底”：高优先级始终按目标顺序置前，普通兵种保持旧相对顺序、新兵种顺接末尾
    const baseNormalOrder: string[] = [];
    const placed = new Set<string>(targetPrio);
    for (const id of state.order) {
      if (!placed.has(id) && itemMap.has(id)) {
        baseNormalOrder.push(id);
        placed.add(id);
      }
    }
    for (const u of targetOrdered) {
      if (!placed.has(u.id)) {
        baseNormalOrder.push(u.id);
        placed.add(u.id);
      }
    }

    let nextOrder: string[];
    if (!canReorder) {
      nextOrder = [...targetPrio, ...baseNormalOrder];
    } else if (!inCombat) {
      // 平时模式：冷却到点即完全对齐理想顺序
      nextOrder = targetOrdered.map(u => u.id);
      state.lastReorderAt = now;
    } else {
      // 战斗模式：仅当同档后方兵种领先 >= 迟滞门槛时才允许超车
      const targetRank = new Map<string, number>();
      targetOrdered.forEach((u, i) => targetRank.set(u.id, i));

      const normal = [...baseNormalOrder];
      const delta = this.cfg.combatHysteresisDelta;
      let swapped = true;
      while (swapped) {
        swapped = false;
        for (let i = 0; i < normal.length - 1; i++) {
          const a = itemMap.get(normal[i])!;
          const b = itemMap.get(normal[i + 1])!;
          const bAheadInTarget = (targetRank.get(b.id) ?? 0) < (targetRank.get(a.id) ?? 0);
          if (bAheadInTarget && b.count >= a.count + delta) {
            normal[i] = b.id;
            normal[i + 1] = a.id;
            swapped = true;
          }
        }
      }

      nextOrder = [...targetPrio, ...normal];
      state.lastReorderAt = now;
    }

    state.order = nextOrder;
    return nextOrder.map(id => itemMap.get(id)!).filter(Boolean);
  }
}
