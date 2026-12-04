import type {
  AppStatus,
  ControlState,
  CursorPoint,
  DiagnosticCaptureRequest,
  DiagnosticCaptureResult,
  DiagnosticsConfigPatch,
  DiagnosticsStatus,
  EnvCheckItem,
  HotkeyConfig,
  HudSnapshot,
  LogEntry,
  SuperCatalog,
  UiRect,
  UnitCatalog,
  UpdateCheckResult
} from './types';

export interface SnapshotEnvelope {
  seq: number;
  age_ms: number;
  state: HudSnapshot;
}

export interface StreamHandlers<T> {
  onMessage: (data: T) => void;
  onStatus?: (connected: boolean) => void;
}

export interface UnifiedStreamHandlers {
  cursor?: boolean;
  onSnapshot?: (env: SnapshotEnvelope) => void;
  onControl?: (ctrl: ControlState) => void;
  onCursor?: (pt: CursorPoint) => void;
  onStatus?: (connected: boolean) => void;
}

/**
 * 单连接多路复用 SSE 订阅器（/api/stream）：
 * 同时接收 snapshot / control / cursor / health，避免占用浏览器同源 6 连接配额导致图标卡死。
 */
export function connectUnifiedStream(handlers: UnifiedStreamHandlers): () => void {
  let closed = false;
  let es: EventSource | null = null;
  let retryMs = 1000;
  let timer: ReturnType<typeof setTimeout> | null = null;
  const url = handlers.cursor ? '/api/stream?cursor=1' : '/api/stream';

  const open = () => {
    if (closed) return;
    es = new EventSource(url);
    es.onopen = () => {
      retryMs = 1000;
      handlers.onStatus?.(true);
    };
    if (handlers.onSnapshot) {
      es.addEventListener('snapshot', (ev: MessageEvent) => {
        try {
          handlers.onSnapshot?.(JSON.parse(ev.data) as SnapshotEnvelope);
        } catch {
          // 忽略偶发坏帧
        }
      });
    }
    if (handlers.onControl) {
      es.addEventListener('control', (ev: MessageEvent) => {
        try {
          handlers.onControl?.(JSON.parse(ev.data) as ControlState);
        } catch {
          // 忽略偶发坏帧
        }
      });
    }
    if (handlers.onCursor) {
      es.addEventListener('cursor', (ev: MessageEvent) => {
        try {
          handlers.onCursor?.(JSON.parse(ev.data) as CursorPoint);
        } catch {
          // 忽略偶发坏帧
        }
      });
    }
    es.onerror = () => {
      handlers.onStatus?.(false);
      es?.close();
      es = null;
      if (!closed) {
        timer = setTimeout(open, retryMs);
        retryMs = Math.min(10000, retryMs * 2);
      }
    };
  };

  open();
  return () => {
    closed = true;
    if (timer) clearTimeout(timer);
    es?.close();
  };
}

/**
 * 带指数退避重连的通用 SSE 订阅器（保留兼容单流模式）。
 */
export function connectSse<T>(url: string, eventName: string, handlers: StreamHandlers<T>): () => void {
  let closed = false;
  let es: EventSource | null = null;
  let retryMs = 1000;
  let timer: ReturnType<typeof setTimeout> | null = null;

  const open = () => {
    if (closed) return;
    es = new EventSource(url);
    es.onopen = () => {
      retryMs = 1000;
      handlers.onStatus?.(true);
    };
    es.addEventListener(eventName, (ev: MessageEvent) => {
      try {
        handlers.onMessage(JSON.parse(ev.data) as T);
      } catch {
        // 忽略偶发坏帧
      }
    });
    es.onerror = () => {
      handlers.onStatus?.(false);
      es?.close();
      es = null;
      if (!closed) {
        timer = setTimeout(open, retryMs);
        retryMs = Math.min(10000, retryMs * 2);
      }
    };
  };

  open();
  return () => {
    closed = true;
    if (timer) clearTimeout(timer);
    es?.close();
  };
}

async function fetchJson<T>(url: string, init?: RequestInit): Promise<T> {
  const res = await fetch(url, init);
  if (!res.ok) throw new Error(`${url} -> HTTP ${res.status}`);
  return (await res.json()) as T;
}

let tokenRequest: Promise<string> | undefined;

async function postJson<T>(url: string, data: unknown, retry = true): Promise<T> {
  tokenRequest ??= fetchJson<{ token: string }>('/api/app/write-token', { cache: 'no-store' })
    .then(payload => payload.token)
    .catch(error => { tokenRequest = undefined; throw error; });
  const token = await tokenRequest;
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', 'X-MoHud-Write-Token': token },
    body: JSON.stringify(data)
  });
  if (res.status === 403 && retry) {
    tokenRequest = undefined;
    return postJson<T>(url, data, false);
  }
  if (!res.ok) throw new Error(`${url} -> HTTP ${res.status}`);
  return (res.status === 204 ? undefined : await res.json()) as T;
}

export const hudApi = {
  getControl: () => fetchJson<ControlState>('/api/control/state'),
  patchControl: (patch: Partial<ControlState>) => postJson<ControlState>('/api/control/state', patch),
  getStatus: () => fetchJson<AppStatus>('/api/app/status'),
  getLogs: () => fetchJson<LogEntry[]>('/api/app/logs'),
  getEnvCheck: () => fetchJson<EnvCheckItem[]>('/api/app/envcheck'),
  checkUpdate: (force = false) =>
    postJson<UpdateCheckResult>(force ? '/api/app/update/check?force=1' : '/api/app/update/check', {}),
  getDiagnosticsStatus: () => fetchJson<DiagnosticsStatus>('/api/diagnostics/status'),
  updateDiagnosticsConfig: (patch: DiagnosticsConfigPatch) =>
    postJson<DiagnosticsStatus>('/api/diagnostics/config', patch),
  captureDiagnostics: (payload: DiagnosticCaptureRequest = {}) =>
    postJson<DiagnosticCaptureResult>('/api/diagnostics/capture', payload),
  openDiagnosticsDir: () => postJson<void>('/api/diagnostics/open-dir', {}),
  setFeedMode: (mode: string, mock_per_team?: number, json_path?: string) =>
    postJson<AppStatus>('/api/app/feed-mode', { mode, mock_per_team, json_path }),
  setOverlay: (visible?: boolean, topmost?: boolean) => postJson<AppStatus>('/api/app/overlay', { visible, topmost }),
  updateHotkeys: (payload: Partial<HotkeyConfig>) => postJson<HotkeyConfig>('/api/app/hotkeys', payload),
  reportCursorRegions: (regions: UiRect[]) => postJson<void>('/api/cursor/regions', regions).catch(() => undefined),
  loadUnitCatalog: () => fetchJson<UnitCatalog>('/data/unit_catalog.json'),
  loadSuperCatalog: () => fetchJson<SuperCatalog>('/data/super_catalog.json'),
  subscribeStream: (handlers: UnifiedStreamHandlers) => connectUnifiedStream(handlers),
  subscribeSnapshots: (onEnvelope: (e: SnapshotEnvelope) => void, onStatus?: (ok: boolean) => void) =>
    connectSse<SnapshotEnvelope>('/api/live/sse', 'snapshot', { onMessage: onEnvelope, onStatus }),
  subscribeControl: (onCtrl: (c: ControlState) => void) =>
    connectSse<ControlState>('/api/control/sse', 'control', { onMessage: onCtrl }),
  subscribeCursor: (onPt: (p: CursorPoint) => void) =>
    connectSse<CursorPoint>('/api/cursor/sse', 'cursor', { onMessage: onPt })
};
