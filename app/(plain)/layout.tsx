import Link from "next/link";
import { Credit } from "@/components/Credit";
import { LegalLinks } from "@/components/LegalLinks";
import { Logo } from "@/components/Logo";

/** Shared frame for the day pass and admin pages: a narrow column, readable on a TV, a laptop or a phone. */
export default function PlainLayout({ children }: { children: React.ReactNode }) {
  return (
    <div className="mx-auto flex min-h-dvh w-full max-w-[46rem] flex-col gap-10 px-4 py-8 sm:px-6">
      <header>
        <Link href="/" aria-label="YouOke home" className="inline-flex">
          <Logo mark="h-9 w-9" word="text-[1.5rem]" />
        </Link>
      </header>
      <main className="flex-1">{children}</main>
      <footer className="flex flex-wrap items-center justify-between gap-x-8 gap-y-3 border-t border-line pt-6 text-sm text-ink-faint">
        <LegalLinks />
        <Credit className="text-sm" />
      </footer>
    </div>
  );
}
