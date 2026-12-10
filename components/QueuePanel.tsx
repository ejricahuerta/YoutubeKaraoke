"use client";

import { useEffect, useState } from "react";
import { formatDuration } from "@/lib/domain/format";
import { dropAfterId } from "@/lib/domain/queue";
import type { QueueItem } from "@/lib/domain/types";
import { displayTitle } from "@/lib/domain/video";
import { Avatar } from "./Avatar";
import { IconButton } from "./IconButton";
import { CloseIcon, MoveIcon, PlayIcon, TopIcon } from "./Icons";
import { SongRow } from "./SongRow";

/**
 * The full "Up next" list. Whoever can control the session (the main screen, or the phone
 * remote) can remove any song, send one to the top, and reorder; other guests can remove
 * only the songs they added.
 *
 * The main screen can also play any waiting song now (`onPlayNow`, which asks first); there
 * it takes the place of "Play next", which Move covers (docs/adr/0023).
 *
 * Reordering works two ways. Dragging, for a mouse. And "Move", for touch screens, keyboards
 * and TV remotes, where dragging does not work: press Move on a song, then press where it goes.
 */
export function QueuePanel({
  queue,
  canControl,
  onRemove,
  onMove,
  onPlayNow,
  emptyText,
}: {
  queue: QueueItem[];
  /** The main screen, or the phone remote (migration 0010). */
  canControl: boolean;
  onRemove: (id: string) => void;
  onMove?: (id: string, afterId: string | null) => void;
  /** Main screen only: play this song now, in place of the one being sung. */
  onPlayNow?: (item: QueueItem) => void;
  emptyText: string;
}) {
  const [dragId, setDragId] = useState<string | null>(null);
  const [overId, setOverId] = useState<string | null>(null);
  const [pickedId, setPickedId] = useState<string | null>(null);
  // The picked song may be played or removed by someone else while the host decides where it goes.
  const movingId = pickedId !== null && queue.some((item) => item.id === pickedId) ? pickedId : null;

  useEffect(() => {
    if (!movingId) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setPickedId(null);
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [movingId]);

  if (queue.length === 0) {
    return <p className="px-2 py-8 text-center text-sm text-ink-faint">{emptyText}</p>;
  }

  /** Puts the dragged or picked song in the place of the row at `targetIndex`. */
  function drop(sourceId: string | null, targetIndex: number) {
    const afterId = dropAfterId(queue, sourceId, targetIndex);
    if (onMove && sourceId && afterId !== undefined) onMove(sourceId, afterId);
    setDragId(null);
    setOverId(null);
    setPickedId(null);
  }

  return (
    <ol className="space-y-0.5">
      {queue.map((item, index) => {
        const mine = item.mine && !canControl;
        const duration = formatDuration(item.durationSeconds);
        return (
          <li
            key={item.id}
            draggable={canControl}
            onDragStart={(e) => {
              setDragId(item.id);
              e.dataTransfer.effectAllowed = "move";
            }}
            onDragOver={(e) => {
              if (!dragId) return;
              e.preventDefault();
              setOverId(item.id);
            }}
            onDragEnd={() => {
              setDragId(null);
              setOverId(null);
            }}
            onDrop={(e) => {
              e.preventDefault();
              drop(dragId, index);
            }}
            className={`rounded-row ${canControl ? "cursor-grab active:cursor-grabbing" : ""} ${
              dragId === item.id ? "opacity-40" : ""
            } ${(overId === item.id && dragId !== item.id) || movingId === item.id ? "bg-stage-300" : ""}`}
          >
            <SongRow
              leading={<Avatar name={item.addedBy} />}
              title={displayTitle(item.title)}
              subtitle={
                <span className="flex gap-3">
                  <span className="tabular-nums text-ink-faint">{index + 1}</span>
                  <span className="min-w-0 truncate">{mine ? <span className="text-ink">You</span> : item.addedBy}</span>
                  {duration ? <span className="tabular-nums text-ink-faint">{duration}</span> : null}
                </span>
              }
              className={`pl-3 ${mine ? "bg-stage-100" : canControl ? "hover:bg-stage-200" : ""}`}
              actions={
                movingId === item.id ? (
                  <IconButton label="Cancel move" onClick={() => setPickedId(null)}>
                    <CloseIcon />
                  </IconButton>
                ) : movingId ? (
                  <button
                    type="button"
                    onClick={() => drop(movingId, index)}
                    aria-label={`Move here, to place ${index + 1}`}
                    className="h-11 rounded-full bg-encore px-4 text-sm font-bold text-on-encore transition hover:bg-encore-hover active:scale-95"
                  >
                    Here
                  </button>
                ) : (
                  <>
                    {canControl && onPlayNow ? (
                      <IconButton primary label={`Play ${item.title} now`} onClick={() => onPlayNow(item)}>
                        <PlayIcon className="h-5 w-5" />
                      </IconButton>
                    ) : null}
                    {canControl && onMove && queue.length > 1 ? (
                      <IconButton label={`Move ${item.title}`} onClick={() => setPickedId(item.id)}>
                        <MoveIcon />
                      </IconButton>
                    ) : null}
                    {canControl && onMove && !onPlayNow && index > 0 ? (
                      <IconButton label={`Play ${item.title} next`} onClick={() => onMove(item.id, null)}>
                        <TopIcon />
                      </IconButton>
                    ) : null}
                    {canControl || item.mine ? (
                      <IconButton label={`Remove ${item.title}`} onClick={() => onRemove(item.id)}>
                        <CloseIcon />
                      </IconButton>
                    ) : null}
                  </>
                )
              }
            />
          </li>
        );
      })}
    </ol>
  );
}
