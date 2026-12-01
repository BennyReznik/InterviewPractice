# InterviewPractice

A local app for practising for technical interviews: LeetCode-style coding problems in C#, where you write a
solution, run it against tests, explain its complexity and review it again later; written questions about AI,
answered in your own words; and system design questions, answered with a diagram and an explanation.

## What's inside

| Lesson | Problems |
|---|---|
| 1. Arrays, strings and hashing | Two Sum, Valid Anagram, Group Anagrams, Longest Consecutive Sequence |
| 2. Two pointers | Valid Palindrome, Two Sum II, Move Zeroes, 3Sum, Container With Most Water |
| 3. Sliding window | Maximum Average Subarray I, Best Time to Buy and Sell Stock, Longest Substring Without Repeating Characters, Minimum Size Subarray Sum, Longest Repeating Character Replacement, Permutation in String |
| 4. Prefix sum | Running Sum, Range Sum Queries, Find Pivot Index, Product of Array Except Self, Subarray Sum Equals K, Contiguous Array |

Each problem has edge cases and a large input that is too slow for a brute-force solution.

**AI questions** (choose them in the list at the top left): 38 questions in eight subjects: using AI at work,
how LLMs work, building with LLMs, designing AI features, safety and risk, your experience with AI, agents,
and AI in production. **Subject** narrows the list to one of them. Write your answer, then **Show key points**
to compare, and **Ask for review** to have the AI tutor check it.

**System design**: 10 questions, such as a URL shortener, a rate limiter, checkout with payments, and a
logging pipeline. Each answer has a **diagram**: add typed boxes (client, load balancer, service, database,
cache, queue, storage, external, note), drag them into place, and drag from the blue dot on a box to another
box to draw an arrow. Click a box or arrow to name it; Delete removes it. Then explain the design in writing.
The tutor reviews the diagram's boxes and arrows together with your explanation.

## Get started

You need [Docker Desktop](https://www.docker.com/products/docker-desktop/) and Git.

```powershell
git clone https://github.com/BennyReznik/InterviewPractice.git
cd InterviewPractice
docker compose up -d --build
```

Open http://localhost:5190. Stop it with `docker compose down`. Your work stays in `work/`, which is never committed.

The first build downloads the .NET and Node images and takes a few minutes. After that the app works offline.

## Use

- **Run tests** (Ctrl+Enter) runs the visible tests.
- **Submit** also runs edge cases and large inputs. It needs both complexities and a filled-in trace table.
- Each test has 2 seconds, so an infinite loop shows "Time limit exceeded".
- Large inputs expose big differences such as O(n) and O(n²). They don't prove a Big-O.
- **Trace table**: fill in what your code does on a small example, step by step. It finds most bugs before you run anything.
  "What goes in each column?" (or hovering over a column name) says what each column wants.
- **Debug** runs one test and records every step, so you can move forward and back (Alt+← and Alt+→) and watch the variables change.
- **Problem description / Interview version**, the switch at the top of the description: the interview version
  tells the problem as an interviewer might, as a story about orders, songs or temperatures, with less detail.
  Ask your questions and name the pattern, then switch back to check. The app remembers your choice.
  **Random question** opens a random problem as a story with its name hidden, until you switch to the description.
- **Hint** shows up to three hints, one at a time, each saying more than the last. Each one asks first,
  because a hint gives away part of the solution. Hints you use are saved with your attempt.
- **Questions to answer** are the follow-up questions an interviewer asks after you solve a problem, such as
  why a step is safe or what changes with different input. Write your answers in the app; the AI tutor checks them.
  They're optional, but a solved problem shows a reminder while any are unanswered.
- **Own tests** run your inputs and compare the result with your prediction. They never decide whether a solution passes.
- **Reviews** come back with growing gaps: 3 days after the first solve, then 4, 10, 20 and 30 days after each review, then every 60 days. Opening a due problem gives you a blank editor; the old solution is kept in `attempts/`.
- **Next problem** appears after a passing submit and opens the next unsolved problem in lesson order.
- **Timer** counts while the tab is open; **Pause** stops it.
- **Suggestions** come from the C# compiler: members of the right type after a dot, parameter hints after `(`, and errors underlined as you type. Turn the checkbox off to practise without help, as in most interviews.
- `Console.WriteLine` output is shown under each test.

## Practise with an AI tutor

Run an AI coding agent, such as Claude Code (`claude`), in this folder next to the app. It reads
`AGENTS.md` (Claude Code reads it through `CLAUDE.md`) and acts as a tutor:

- Type **review** after a run or submit: it checks your code, trace table, complexities and answers.
- Type **hint** when you're stuck: you get one small hint, not the solution.

`verify/` contains reference solutions. Don't open it if you want to solve the problems yourself.

## Files

| Path | Contents |
|---|---|
| `work/{problem}/Solution.cs` | your current code |
| `work/{problem}/notes.json` | your complexities, trace table, answers, own tests and time |
| `work/{problem}/review.json` | when the problem is due for review |
| `work/{problem}/attempts/` | every submission with its results |
| `work/latest.json` | the latest run, or the written answer you asked to have reviewed |
| `work/ai/{id}.json` | your answer to an AI question |
| `work/design/{id}.json` | your design answer and diagram |
| `questions/` | written questions and their key points |
| `problems/` | descriptions, starter code and tests |
| `verify/` | reference and known-bad solutions |
| `src/` | the app |

## Add a problem

1. Add `problems/{id}.json`, copying an existing one. `order` sets its place within the lesson. `compare` is `exact`, `unordered`, `unordered-groups`, or `close` (numbers within 0.00001, for averages).
   For problems that change an argument in place, set `resultArg` to its position. Give each trace column a description in `traceHelp`. Add at least two interview `variants`: the same problem as a story,
   ending with "In the code:" and what the parameters mean. Add at least two follow-up `questions` and two `hints`, from a small nudge to the main idea.
2. For a large input, add a generator in `src/Problems.cs` and list it under `generated`.
3. Add `verify/{id}.reference.passed.cs`, and bad solutions named for the status they should get.
4. Check everything:

```powershell
docker compose build
docker compose run --rm verify
```

## Safety

The site listens only on this computer. Code runs in a container with no internet access, a read-only
file system, and limited memory, CPU and processes. This is meant for your own code, not for strangers'.
