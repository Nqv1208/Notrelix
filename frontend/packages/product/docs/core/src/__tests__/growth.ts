/** The second input is this many times the first. */
const TIMES = 8;

/** Processor time this process has used, in microseconds; waiting for a busy machine does not count. */
function used(): number {
  const { user, system } = process.cpuUsage();
  return user + system;
}

/**
 * Whether the work grows with the input, not with its square. The same function runs on an input and on one eight
 * times as large: work in one pass then takes about 8 times as long, quadratic work 64 times. The limit lies between.
 *
 * Only the ratio counts, never a number of milliseconds, so a slow or busy machine gives the same answer. The two
 * sizes take turns and the cheapest run of each is compared, so one disturbed run does not decide.
 */
export function growsWithInput<T>(
  run: (input: T) => unknown,
  inputOf: (size: number) => T,
  { size, rounds }: { readonly size: number; readonly rounds: number },
): { readonly ratio: number; readonly linear: boolean } {
  const inputs = [inputOf(size), inputOf(size * TIMES)] as const;
  const cheapest = [Infinity, Infinity] as [number, number];
  for (let round = 0; round < rounds; round += 1)
    for (const which of [0, 1] as const) {
      const before = used();
      run(inputs[which]);
      cheapest[which] = Math.min(cheapest[which], used() - before);
    }
  const ratio = cheapest[1] / Math.max(cheapest[0], 1);
  return { ratio, linear: ratio < TIMES * 3 };
}
