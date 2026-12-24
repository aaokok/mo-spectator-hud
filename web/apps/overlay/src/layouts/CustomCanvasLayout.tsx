import React from 'react';
import {
  computeCanvasFrames,
  normalizeCustomLayout,
  resolveWidgetRect
} from '@mo-hud/shared';
import { resolveEffectRuntime } from '../effects/effectStyle';
import type { HudLayoutProps } from './DefaultEsportsLayout';
import { TopBar, type HudThemeVariant } from '../widgets/TopBar';
import { MatchScoreWidget, TeamCashWidget, TeamPowerWidget } from '../widgets/TopBarModules';
import { UnitRail } from '../widgets/UnitRail';
import { SuperWeaponRail } from '../widgets/SuperWeaponBar';
import { BuildQueueColumn } from '../widgets/BuildQueueColumn';

export const CustomCanvasLayout: React.FC<HudLayoutProps> = ({
  snapshot,
  model,
  control,
  unitCatalog,
  superCatalog,
  unitDeltas,
  dyingHeroes,
  finishedQueues,
  designW,
  designH,
  editorMode = false
}) => {
  const layout = normalizeCustomLayout(control.custom_layout);
  const frames = computeCanvasFrames(designW, designH, snapshot.screen);
  const fx = resolveEffectRuntime(control);

  const leftPlayers = model.teams[0].players;
  const rightPlayers = model.teams[1].players;
  const allPlayers = [...leftPlayers, ...rightPlayers];

  return (
    <div className="relative pointer-events-none" style={{ width: designW, height: designH }}>
      {layout.widgets.map(widget => {
        const rect = resolveWidgetRect(widget, frames);
        const variant: HudThemeVariant =
          widget.variant === 'inherit' ? layout.base_variant : widget.variant;

        switch (widget.id) {
          case 'top-scoreboard':
            return (
              <TopBar
                key={widget.id}
                model={model}
                control={control}
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                scale={rect.scale}
                ignoreVisibility={editorMode}
              />
            );
          case 'match-score-center':
            return (
              <MatchScoreWidget
                key={widget.id}
                model={model}
                control={control}
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                ignoreVisibility={editorMode}
              />
            );
          case 'cash-left':
            return (
              <TeamCashWidget
                key={widget.id}
                players={leftPlayers}
                side="left"
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
              />
            );
          case 'cash-right':
            return (
              <TeamCashWidget
                key={widget.id}
                players={rightPlayers}
                side="right"
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
              />
            );
          case 'power-left':
            return (
              <TeamPowerWidget
                key={widget.id}
                players={leftPlayers}
                side="left"
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
              />
            );
          case 'power-right':
            return (
              <TeamPowerWidget
                key={widget.id}
                players={rightPlayers}
                side="right"
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
              />
            );
          case 'unit-rail-left':
            return (
              <UnitRail
                key={widget.id}
                players={leftPlayers}
                side="left"
                perTeam={model.perTeam}
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
                includeSupers={false}
                maxItems={widget.max_items}
                gridCols={widget.grid_cols}
                gridRows={widget.grid_rows}
                showOverflow={widget.show_overflow !== false}
                ignoreVisibility={editorMode}
                flipEnabled={fx.flipEnabled}
                flipDurationMs={fx.flipDurationMs}
                countDeltaEnabled={fx.countDeltaEnabled}
                control={control}
                catalog={unitCatalog}
                superCatalog={superCatalog}
                unitDeltas={unitDeltas}
                dyingHeroes={dyingHeroes}
              />
            );
          case 'unit-rail-right':
            return (
              <UnitRail
                key={widget.id}
                players={rightPlayers}
                side="right"
                perTeam={model.perTeam}
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
                includeSupers={false}
                maxItems={widget.max_items}
                gridCols={widget.grid_cols}
                gridRows={widget.grid_rows}
                showOverflow={widget.show_overflow !== false}
                ignoreVisibility={editorMode}
                flipEnabled={fx.flipEnabled}
                flipDurationMs={fx.flipDurationMs}
                countDeltaEnabled={fx.countDeltaEnabled}
                control={control}
                catalog={unitCatalog}
                superCatalog={superCatalog}
                unitDeltas={unitDeltas}
                dyingHeroes={dyingHeroes}
              />
            );
          case 'super-bar-left':
            return (
              <SuperWeaponRail
                key={widget.id}
                players={leftPlayers}
                side="left"
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
                maxItems={widget.max_items}
                gridCols={widget.grid_cols}
                gridRows={widget.grid_rows}
                showOverflow={widget.show_overflow !== false}
                ignoreVisibility={editorMode}
                control={control}
                superCatalog={superCatalog}
              />
            );
          case 'super-bar-right':
            return (
              <SuperWeaponRail
                key={widget.id}
                players={rightPlayers}
                side="right"
                variant={variant}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
                maxItems={widget.max_items}
                gridCols={widget.grid_cols}
                gridRows={widget.grid_rows}
                showOverflow={widget.show_overflow !== false}
                ignoreVisibility={editorMode}
                control={control}
                superCatalog={superCatalog}
              />
            );
          case 'build-queue':
            return (
              <BuildQueueColumn
                key={widget.id}
                players={allPlayers}
                perTeam={model.perTeam}
                variant={variant}
                control={control}
                catalog={unitCatalog}
                menuOpen={model.menuOpen}
                stolenTechEnabled={snapshot.options?.stolen_tech ?? true}
                finishedQueues={finishedQueues}
                leftPx={rect.left}
                topPx={rect.top}
                widthPx={rect.width}
                heightPx={rect.height}
                scale={rect.scale}
                orientation={rect.orientation}
                ignoreVisibility={editorMode}
                queueFinishEnabled={fx.queueFinishEnabled}
              />
            );
          default:
            return null;
        }
      })}
    </div>
  );
};
