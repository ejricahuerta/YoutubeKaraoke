import { QrCode } from "../QrCode";
import type { JoinInfo } from "./JoinCard";

/** The main screen before the first song: how to join, as large as it can be. */
export function HostLobby({ joinUrl, joinHost, code }: JoinInfo) {
  return (
    <div className="flex h-full flex-col items-center justify-center gap-10 p-10 sm:flex-row sm:gap-20">
      <div className="flex min-w-0 max-w-[36rem] flex-col gap-8">
        <h1 className="font-display text-[6.5rem] font-extrabold leading-[0.95] tracking-[-0.03em]">Who&apos;s singing first?</h1>
        <p className="text-[1.875rem] font-medium leading-[1.35] text-ink-muted">
          Point your phone&apos;s camera at the code, type your name and pick a song. It plays here when it&apos;s your turn.
        </p>
      </div>
      <div className="flex shrink-0 flex-col items-center gap-6">
        <QrCode url={joinUrl} className="w-[21rem] rounded-card" />
        <p className="max-w-[24rem] text-center text-[1.5rem] font-medium leading-[1.875rem] text-ink-muted">
          No camera? Go to
          <span className="block font-bold text-ink [overflow-wrap:anywhere]">{joinHost}</span>
          and enter
        </p>
        <p className="font-mono text-[4.5rem] leading-none tracking-[0.14em] [margin-right:-0.14em]">{code}</p>
      </div>
    </div>
  );
}
