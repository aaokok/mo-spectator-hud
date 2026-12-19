import React, { useEffect, useMemo, useState } from 'react';
import { hudApi, type ControlState, type HudSnapshot, type UiRect } from '@mo-hud/shared';
import { useOverlayStore } from './store/useOverlayStore';
import { resolveLayout } from './layouts/DefaultEsportsLayout';
import { OverlayChrome } from './widgets/OverlayChrome';

export const App: React.FC = () => {
  const snapshot = useOverlayStore(s => s.snapshot);
  const model = useOverlayStore(s => s.model);
  const matchRevision = useOverlayStore(s => s.matchRevision);
  const lastReceivedAt = useOverlayStore(s => s.lastReceivedAt);
  const control = useOverlayStore(s => s.control);
  const cursor = useOverlayStore(s => s.cursor);
  const unitCatalog = useOverlayStore(s => s.unitCatalog);
  const superCatalog = useOverlayStore(s => s.superCatalog);
  const unitDeltas = useOverlayStore(s => s.unitDeltas);
  const dyingHeroes = useOverlayStore(s => s.dyingHeroes);
  const finishedQueues = useOverlayStore(s => s.finishedQueues);
  const pruneExpiredEffects = useOverlayStore(s => s.pruneExpiredEffects);

  const setSnapshot = useOverlayStore(s => s.setSnapshot);
  const setConnected = useOverlayStore(s => s.setConnected);
  const setControl = useOverlayStore(s => s.setControl);
  const setCursor = useOverlayStore(s => s.setCursor);
  const setCatalogs = useOverlayStore(s => s.setCatalogs);

  const [viewport, setViewport] = useState({ w: window.innerWidth, h: window.innerHeight });
  const [client, setClient] = useState<{ w: number; h: number }>();
  const [stale, setStale] = useState(false);

  const params = useMemo(() => new URLSearchParams(window.location.search), []);
  const isLocalWindow = params.get('local') === '1';
  const isPreviewFrame = params.get('preview') === '1';
  const reportCursorRegions = params.get('cursorregions') === '1';
  const noCursor = params.get('nocursor') === '1';
  const darkBg = params.get('bg') === 'dark';

  useEffect(() => {
    if (!isLocalWindow) return;
    const webview = (window as Window & { chrome?: { webview?: EventTarget } }).chrome?.webview;
    if (!webview) return;
    // WebView2 rounds innerWidth to CSS pixels, losing up to two physical
    // pixels at fractional DPI. The desktop tracker knows the exact client.
    const onSize = (event: Event) => {
      const msg = (event as MessageEvent).data;
      if (msg?.type === 'hud-client-size' && msg.width > 0 && msg.height > 0)
        setClient({ w: msg.width, h: msg.height });
    };
    webview.addEventListener('message', onSize);
    return () => webview.removeEventListener('message', onSize);
  }, [isLocalWindow]);

  useEffect(() => {
    const onResize = () => setViewport({ w: window.innerWidth, h: window.innerHeight });
    window.addEventListener('resize', onResize);
    return () => window.removeEventListener('resize', onResize);
  }, []);

  useEffect(() => {
    Promise.all([hudApi.loadUnitCatalog(), hudApi.loadSuperCatalog()])
      .then(([u, s]) => setCatalogs(u, s))
      .catch(() => undefined);

    // 控制台内嵌预览 iframe：优先接收父窗口 postMessage 转发的 snapshot/control，零 SSE 连接占用！
    if (isPreviewFrame && window.parent !== window) {
      const onMsg = (ev: MessageEvent) => {
        if (ev.origin !== window.location.origin || !ev.data || typeof ev.data !== 'object') return;
        const msg = ev.data as { type?: string; snapshot?: HudSnapshot; control?: ControlState };
        if (msg.type === 'hud-preview-sync') {
          if (msg.snapshot) setSnapshot(msg.snapshot);
          if (msg.control) setControl(msg.control);
          setConnected(true);
        }
      };
      window.addEventListener('message', onMsg);
      window.parent.postMessage({ type: 'hud-preview-ready' }, window.location.origin);
      return () => window.removeEventListener('message', onMsg);
    }

    // 真实浮层 / OBS 浏览器源：使用 /api/stream 单连接多路复用（仅占 1 条 HTTP 连接，彻底释放图标加载通道）
    const stopStream = hudApi.subscribeStream({
      cursor: !noCursor,
      onSnapshot: env => setSnapshot(env.state),
      onControl: setControl,
      onCursor: noCursor ? undefined : setCursor,
      onStatus: setConnected
    });

    return () => {
      stopStream();
    };
  }, [isPreviewFrame, noCursor, setCatalogs, setConnected, setControl, setCursor, setSnapshot]);

  // 独立新鲜度监控（3 秒无新快照进入陈旧淡出态）+ 定期清理 0.75s 快速阵亡残影与完工微光
  useEffect(() => {
    const id = setInterval(() => {
      const st = useOverlayStore.getState();
      const ok = st.snapshot?.ok;
      const last = st.lastReceivedAt;
      setStale(Boolean(ok && last > 0 && Date.now() - last > 3000));
      pruneExpiredEffects();
    }, 250);
    return () => clearInterval(id);
  }, [pruneExpiredEffects]);

  // 真实本地浮层窗口定期上报不透明面板矩形，供后端判断鼠标遮挡
  useEffect(() => {
    if (!reportCursorRegions) return;
    const id = setInterval(() => {
      const nodes = document.querySelectorAll<HTMLElement>('[data-hud-panel="1"]');
      const rects: UiRect[] = [];
      nodes.forEach(el => {
        const r = el.getBoundingClientRect();
        if (r.width > 0 && r.height > 0) rects.push({ x: r.left, y: r.top, w: r.width, h: r.height });
      });
      hudApi.reportCursorRegions(rects);
    }, 800);
    return () => clearInterval(id);
  }, [reportCursorRegions]);

  const observerBlocked = Boolean(
    control.observer_gate && snapshot?.ok && !snapshot.observer?.is_observer
  );
  const showHud = Boolean(snapshot?.ok && model && !observerBlocked);

  // 对齐原项目 overlay 缩放：设计容器直接铺满窗口（W/u × H/u），避免非 16:9 双重留边错位
  const size = client && snapshot?.screen?.queue_rect
    ? { w: client.w / window.devicePixelRatio, h: client.h / window.devicePixelRatio }
    : viewport;
  const u = Math.min(Math.max(320, size.w) / 1920, Math.max(240, size.h) / 1080);
  const designW = Math.max(320, size.w) / u;
  const designH = Math.max(240, size.h) / u;
  const LayoutComponent = resolveLayout(control.layout_id).Component;

  return (
    <div
      className="relative w-screen h-screen bg-transparent overflow-hidden"
      style={
        darkBg
          ? { background: 'radial-gradient(circle at 50% 42%, #1d2a3d 0%, #0e1624 58%, #070b12 100%)' }
          : undefined
      }
    >
      {showHud && snapshot && model && (
        <div
          className={`absolute top-0 left-0 origin-top-left transition-opacity duration-300 ${stale ? 'opacity-25' : 'opacity-100'}`}
          style={{
            width: designW,
            height: designH,
            transform: `scale(${u})`
          }}
        >
          <LayoutComponent
            key={matchRevision}
            snapshot={snapshot}
            model={model}
            control={control}
            unitCatalog={unitCatalog}
            superCatalog={superCatalog}
            unitDeltas={unitDeltas}
            dyingHeroes={dyingHeroes}
            finishedQueues={finishedQueues}
            designW={designW}
            designH={designH}
            localWindow={isLocalWindow}
          />
        </div>
      )}

      <OverlayChrome
        cursor={cursor}
        showCursor={!noCursor && control.cursor_indicator}
        stale={stale && Boolean(lastReceivedAt)}
        isLocalWindow={isLocalWindow}
        showWaitHint={control.show_wait_hint}
        waitingPhase={showHud ? null : (snapshot?.phase ?? 'no_client')}
      />
    </div>
  );
};
