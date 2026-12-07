# How neapnote calculates

This page describes the whole way from an entry to a hint, with formulas and examples. The short version without technical terms is in the app under “How the analysis works”.

All examples are made up. The figures marked in the source of this page (results, rule values and the inputs of the main examples) are computed again by a test with the code that also computes the hints (`StatisticsDocTests`). Not marked are the formulas, the other inputs and the values in the section “Measured” and in the appendix.

neapnote is not a medical device. A hint shows a pattern in one’s own entries, that is, a possible connection. It says nothing about why things come up together. Using it is voluntary and your own responsibility, without warranty.

## 1. Which days count

- The last <!--v:range-->730<!--/v--> days are looked at. The period is fixed, like all other rules: anything one could turn until a hint appears makes the check worthless.
- Features and recorded days come only from modules that are switched on, heart values only with “Read heart values”. Crashes count even when the module “Crash” is switched off.
- A day is **recorded** if something other than a crash or a note is logged on it. Values from Health Connect alone are not enough.
- A **usable day** is recorded and lies neither in a crash nor in the <!--v:after-->2<!--/v--> days after one. The last of the <!--v:window-->3<!--/v--> days after it must be today or earlier, and one of them must be recorded or a crash must have begun in them. Otherwise it is unknown whether a crash followed.
- A missing value stays a gap. The exception are lists to choose from: logging something under food or medication on a day answers everything not chosen with “no”; for kinds of movement this holds on days with at least one activity, for the cycle phase on days with a chosen phase.

## 2. From an entry to a yes/no question

Every feature becomes a question that a day answers with yes or no.

- Yes/no features (such as “coffee”) enter directly.
- Numbers (such as sleep duration) are split at one’s own lower and upper quarter. The cut is the value that comes closest to a quarter of the days; <!--v:quarter.min-->15<!--/v--> to <!--v:quarter.max-->50<!--/v--> % are allowed. At least <!--v:distinct-->4<!--/v--> different values are needed.
- There are also pairs (“little sleep and high exertion on the same day”) from at most <!--v:pairs.candidates-->12<!--/v--> candidates, so at most <!--v:pairs.max-->66<!--/v--> pairs. Which ones depends only on the data logged and a fixed order, never on the result.

A check is made only with at least <!--v:min.known-->14<!--/v--> usable days with a value, at least <!--v:min.side-->5<!--/v--> days with and <!--v:min.side-->5<!--/v--> without the feature, and for pairs at least <!--v:min.pair-->7<!--/v--> days on which both halves apply.

Symptoms and pain are not features of the hints, as they are often early signs or aftermath.

## 3. What is compared

What is counted are **crashes, not days**. Crashes that begin on the same day count as one.

- `c`: crashes with at least one usable day with a value in the <!--v:window-->3<!--/v--> days before
- `a`: of those, the crashes with the feature on at least one of these days
- `p₀`: the same share for all other days on which a crash could have begun (not in a crash, and also with at least one usable day with a value before)

If the feature came up before none of these other days, the test counts half a day: p₀ = <!--v:floor-->0.5<!--/v--> / number of other days. Otherwise p would be 0 and the lift infinite. This only happens when the feature came up solely right before crashes.

**Example:** <!--v:hint.c-->12<!--/v--> crashes, <!--v:hint.a-->9<!--/v--> of them with housework before; otherwise in <!--v:hint.share-->25<!--/v--> % of cases. So `c = 12`, `a = 9`, `p₀ = 0.25`. Without a difference, `c · p₀` = <!--v:hint.expected-->3<!--/v--> would be expected.

As the question is “on at least one of <!--v:window-->3<!--/v--> days”, `p₀` is larger than the share of days. With independent days and `x` as the share of days with the feature:

```
p₀ = 1 − (1 − x)³
```

A feature on about <!--v:rare.days-->9<!--/v--> % of days thus gives 25 %. If the lower quarter covers <!--v:quarter.min-->15<!--/v--> to <!--v:quarter.aim-->25<!--/v--> % of days, it is already <!--v:quarter.low-->39<!--/v--> to <!--v:quarter.high-->58<!--/v--> %, and more on short scales with more days.

## 4. The binomial test

Question: how often would `a` or more hits among `c` crashes come about if every crash hit independently with the share `p₀`? It is like drawing from a bag with 25 % red balls, putting each back.

```
p = sum over k = a … c of  (c choose k) · p₀^k · (1 − p₀)^(c − k)
```

The test is computed exactly and one-sided; `p₀` itself is estimated from the same days. It only asks about “more often”. The app never shows “less often”, which would read like advice.

| Hits | otherwise | p |
|---|---|---|
| <!--v:hint.a-->9<!--/v--> of <!--v:hint.c-->12<!--/v--> | <!--v:hint.share-->25<!--/v--> % | <!--v:hint.p-->0.00039<!--/v--> |
| <!--v:nohint.a-->7<!--/v--> of <!--v:nohint.c-->10<!--/v--> | <!--v:nohint.share-->30<!--/v--> % | <!--v:nohint.p-->0.0106<!--/v--> |
| 4 of 10 | 30 % | <!--v:four.p-->0.35<!--/v--> |
| 3 of 3 | 25 % | <!--v:three.p-->0.016<!--/v--> |

A small p means: chance alone seldom gives such a result. It does not say how certain the pattern is.

## 5. Many checks: Benjamini-Hochberg

With a usual choice of modules, about <!--v:checks-->100<!--/v--> features and pairs are checked, at most <!--v:max.tests-->200<!--/v-->. Asking that often turns up something by chance, too. So p becomes the stricter value q. The p-values are sorted in ascending order (rank 1 is the smallest), `m` is the number of checks:

```
q(rank) = p(rank) · m / rank        at most 1, and never larger than q of the next rank
```

`p · m` is the number of hits that chance alone would lead one to expect up to this limit, the rank is the number found.

**Example with 10 checks** (the other six have p = 1):

| Rank | p | q |
|---|---|---|
| 1 | 0.0005 | <!--v:bh.1-->0.005<!--/v--> |
| 2 | 0.008 | <!--v:bh.2-->0.040<!--/v--> |
| 3 | 0.02 | <!--v:bh.3-->0.067<!--/v--> |
| 4 | 0.03 | <!--v:bh.4-->0.075<!--/v--> |

In the example with <!--v:hint.a-->9<!--/v--> of <!--v:hint.c-->12<!--/v-->, with 100 checks and rank 1, q = <!--v:hint.q-->0.039<!--/v-->.

## 6. Lift and strength

The lift says how many times as often the feature came up before crashes:

```
lift = (a / c) / p₀
```

`p₀` as in section 3, so at least the half day. In the example: 75 % / 25 % = <!--v:hint.lift-->3<!--/v-->.

| Strength | q at most | lift at least |
|---|---|---|
| clear | <!--v:q.clear-->0.01<!--/v--> | <!--v:lift.clear-->2<!--/v--> |
| medium | <!--v:q.medium.max-->0.05<!--/v--> | <!--v:lift.medium.min-->1.5<!--/v--> |
| weak | <!--v:q.weak-->0.10<!--/v--> | <!--v:lift.weak-->1.25<!--/v--> |

The feature must also have come up before at least <!--v:min.crashes-->3<!--/v--> crashes. Hints appear only from <!--v:unlock.days-->28<!--/v--> recorded days and <!--v:unlock.crashes-->3<!--/v--> crashes on.

- <!--v:hint.a-->9<!--/v--> of <!--v:hint.c-->12<!--/v--> at <!--v:hint.share-->25<!--/v--> %: lift <!--v:hint.lift-->3<!--/v-->, q <!--v:hint.q-->0.039<!--/v-->, so **medium**.
- <!--v:nohint.a-->7<!--/v--> of <!--v:nohint.c-->10<!--/v--> at <!--v:nohint.share-->30<!--/v--> %: lift <!--v:nohint.lift-->2.33<!--/v-->, but on rank 1 q = <!--v:nohint.q-->1<!--/v-->, so **no hint**. If other things stand out more, the result stands further down the list (rank 2, 3 …), and q can be smaller.

One strong feature easily pulls many pairs along. So a pair appears only if no better ranked pair contains one of its halves. This keeps most of these pairs away, not all.

## 7. Fisher and Mann-Whitney

Both run alongside. They decide nothing, and no screen shows their p-values.

- **Fisher’s test** counts days, one-sided (only “more often”): within <!--v:window-->3<!--/v--> days after <!--v:fisher.hits-->9<!--/v--> of <!--v:fisher.days-->30<!--/v--> days with the feature a crash began, without it after <!--v:fisher.otherhits-->11<!--/v--> of <!--v:fisher.otherdays-->90<!--/v-->; p = <!--v:fisher.p-->0.028<!--/v-->.
- **The Mann-Whitney test** compares the ranks of values: 5 / 5.5 / 6 hours of sleep against 6.5 / 7 / 7.5 / 8; p = <!--v:mw.p-->0.052<!--/v--> (normal approximation, two-sided), although the groups are completely separate. Seven values are few.

Both treat every day as independent, although neighbouring days are often alike. This makes the evidence look stronger than it is. In Fisher’s test one crash also marks <!--v:window-->3<!--/v--> days before it; the Mann-Whitney test runs separately for each distance of 1 to <!--v:window-->3<!--/v--> days.

## 8. The crash review

The review describes a single crash. It is not a test and never gives a hint.

- The <!--v:window-->3<!--/v--> days before the crash are compared with the <!--v:review.base-->90<!--/v--> days before those, without crash and recovery days. <!--v:review.min-->14<!--/v--> usable days are needed, per feature at least <!--v:review.window-->2<!--/v--> days with a value in the window and <!--v:review.windows-->10<!--/v--> comparison windows of the same length.
- A number appears if at most <!--v:review.number-->5<!--/v--> % of the comparison windows lie at least as far out on this side and the distance from the average is noticeable in daily life. A yes/no feature appears at <!--v:review.yesno-->10<!--/v--> % at most, and only if it came up more often.
- Symptoms and pain are shown here, too. On a recorded day with the module switched on, no entry there counts as “none” (0).
- A yes/no feature that came up before the crash, but in the <!--v:review.base-->90<!--/v--> days before that not at all or only on crash and recovery days, is listed without a comparison in one of two lines of its own.
- Even in perfectly ordinary <!--v:window-->3<!--/v-->-day stretches, a few values usually fall outside. A single line therefore says little.

## 9. Measured

With generated diaries without any built-in effect (2,000 per variant, 365 days), some hint appeared in 86, 90 and 92 cases, a clear one in 5, 9 and 9 (independent days, strongly dependent days, clustered crashes). With Fisher’s test over days it was 37.6 % of the diaries with strongly dependent days in an earlier measurement.

A clear built-in effect of a pair was the strongest pair hint in 90 % of the diaries after two years; it appeared in 62 % after one year and in 18 % after half a year.

How this was measured is described in the appendix.

## 10. Limits

- **Few crashes:** 3 of 3 at 25 % gives p = <!--v:three.p-->0.016<!--/v-->. With 100 checks that is not enough on rank 1.
- **Frequent features:** coffee on <!--v:coffee-->60<!--/v--> % of days gives `p₀` = <!--v:frequent.expected-->94<!--/v--> %. Even before 10 of 10 crashes the lift would be only <!--v:frequent.lift-->1.07<!--/v-->. Features on more than about 40 % of days can hardly stand out.
- **Pairs:** if two pairs share a half (such as “high exertion”), at most the stronger one appears. This rule does not push out hints on single features.
- **Together does not mean why:** a third thing can go along with both, and some may already be an early sign.
- **No hint does not mean that there is nothing.**
- **Entries are not neutral:** logging more or less on bad days shifts the figures.

## Appendix: measured values

All measurements use generated diaries with 365 days and a usual choice of modules, in three variants: independent days; strongly similar neighbouring days (each value follows the day before by 70 %, AR(1) with φ = 0.7); clustered crashes (three times the crash rate for 7 days after a crash). The measurements run as tests with fixed seeds.

**Hints without a built-in effect.** A correct test gives some hint in about 10 % of the diaries and a clear one in about 1 %. The test fails if the rate is clearly higher (one-sided, exact binomial, α = 0.01): in the normal run 500 diaries per variant with at most 11 clear hints and 66 of any kind, in the long run 2,000 with at most 31 and 232. A diary with too few crashes counts as “no hint”. Measured at 2,000: some hint in 86 / 90 / 92 diaries, a clear one in 5 / 9 / 9.

**Why crashes are counted, not days.** With Fisher’s test over days (each day counted as independent), strongly similar neighbouring days gave a hint in 37.6 % of the diaries and a clear one in 9.6 % (500 diaries per variant); already at φ = 0.3, “clear” was above the limit. Each crash marks three days in a row, and neighbouring days carry almost the same values. Counted over crashes (section 4), all three variants stayed within the limits.

**Built-in effect.** On 12 % of days little sleep and high exertion come up together; after that a crash follows 2 days later with 60 %; otherwise there is one crash in 30 days on average (φ = 0.3, 100 diaries each). After 730 days this pair was the strongest pair hint in 90 % of the diaries (the test requires at least 85 %), after 365 days it appeared in 62 % (at least 40 %), after 180 days in 18 % (only recorded). A pair with one feature outside the effect appeared in 10 % of the diaries after 730 days (at most 15 %) and in 20 % after 365 days (at most 30 %).

**Crash review.** 200 diaries per variant, plus symptoms and pain without any relation to the crashes. Counted per diary is the share of comparisons that give a line. Expected are at most 10 % (for numbers 5 % per side); ties, steps and the minimum distance push the share down.

| Variant | Reviews | with a line | lines per crash | more than 5 lines | numbers | yes/no | symptoms and pain |
|---|---|---|---|---|---|---|---|
| independent | 2,176 | 77 % | 1.91 | 2.6 % | 9.1 % | 4.1 % | 5.8 % |
| clustered | 3,168 | 60 % | 1.56 | 2.7 % | 9.9 % | 4.2 % | 6.2 % |
| similar neighbouring days | 2,176 | 82 % | 2.33 | 4.3 % | 12.1 % | 3.5 % | 5.8 % |

With strongly similar neighbouring days the numbers are slightly above 10 %: the 90 comparison days then contain fewer independent days, and the window before the crash lies at their edge. The test allows at most 15 % there.
