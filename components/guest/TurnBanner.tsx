import { ordinal } from "@/lib/domain/format";
import type { QueuedSong } from "@/lib/domain/queue";
import type { QueueItem } from "@/lib/domain/types";
import { displayTitle } from "@/lib/domain/video";

/** The spotlight card shown only when this guest is singing now or next; nothing otherwise. */
export function TurnBanner({ onNow, next, hasCurrent }: { onNow: QueueItem | null; next: QueuedSong | undefined; hasCurrent: boolean }) {
  if (onNow) return <Spotlight title="Your song is on!" song={displayTitle(onNow.title)} />;
  if (next?.index === 0) {
    return (
      <Spotlight
        title="You're next, head to the mic"
        song={displayTitle(next.item.title)}
        when={hasCurrent ? "Starts after this song" : "Starting now"}
      />
    );
  }
  return null;
}

/** Whether TurnBanner has something to show. */
export function isTurnSoon(onNow: QueueItem | null, next: QueuedSong | undefined): boolean {
  return onNow !== null || next?.index === 0;
}

function Spotlight({ title, song, when }: { title: string; song: string; when?: string }) {
  return (
    <div className="animate-rise mb-3 rounded-card bg-spotlight px-5 pb-5 pt-6 text-on-spotlight">
      <p className="font-display text-[2.75rem] font-extrabold leading-[0.95] tracking-tight">{title}</p>
      <p className="mt-3.5 text-lg font-bold leading-6">{song}</p>
      {when ? <p className="mt-1 text-sm font-semibold">{when}</p> : null}
    </div>
  );
}

/** A guest's place in line when their turn is not next yet. */
export function NextSongCard({ next, wait }: { next: QueuedSong; wait: string }) {
  return (
    <div className="mb-3 rounded-card bg-stage-100 p-4">
      <p className="text-sm font-semibold text-ink-muted">Your next song</p>
      <p className="mt-2 flex items-baseline gap-2.5">
        <span className="font-display text-[2.5rem] font-extrabold leading-none tracking-tight">{ordinal(next.index + 1)}</span>
        <span className="text-base font-semibold text-ink-muted">in line, {wait}</span>
      </p>
      <p className="mt-2 truncate text-base font-semibold">{displayTitle(next.item.title)}</p>
    </div>
  );
}
