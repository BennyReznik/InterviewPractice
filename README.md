# InterviewPractice

A local app for practicing for technical interviews: LeetCode-style coding problems, where you write a
solution in C# or JavaScript, run it against tests, explain its complexity and review it again later; written questions about AI,
answered in your own words; and system design questions, answered with a diagram and an explanation.

**Free and open source (MIT) · Windows, Mac and Linux · nothing to install · [Download](https://github.com/BennyReznik/InterviewPractice/releases/latest)** ([how to start it](#get-started))

The video guide (about 3½ minutes): downloading and starting the app, choosing your AI tutor, solving a problem from
start to finish, the design patterns, the AI engineer path, and the AI and system design questions. The tutor's
answer in it is an example, and the unzipping and the Windows warning are drawn to show the steps.

https://github.com/user-attachments/assets/1d881343-19e2-433d-bc87-04aff488ca22

## What's inside

| Lesson | Problems |
|---|---|
| 1. Arrays, strings and hashing | Two Sum, Valid Anagram, Group Anagrams, Longest Consecutive Sequence |
| 2. Two pointers | Valid Palindrome, Two Sum II, Move Zeroes, 3Sum, Container With Most Water |
| 3. Sliding window | Maximum Average Subarray I, Best Time to Buy and Sell Stock, Longest Substring Without Repeating Characters, Minimum Size Subarray Sum, Longest Repeating Character Replacement, Permutation in String |
| 4. Prefix sum | Running Sum, Range Sum Queries, Find Pivot Index, Product of Array Except Self, Subarray Sum Equals K, Contiguous Array |
| 5. Binary search | Binary Search, Search Insert Position, Search a 2D Matrix, Koko Eating Bananas, Find Minimum in Rotated Sorted Array, Search in Rotated Sorted Array |
| 6. Stack | Valid Parentheses, Min Stack, Evaluate Reverse Polish Notation, Daily Temperatures, Car Fleet |
| 7. Linked list | Reverse Linked List, Merge Two Sorted Lists, Middle of the Linked List, Linked List Cycle, Remove Nth Node From End of List, Reorder List |
| 8. Trees | Maximum Depth, Invert Binary Tree, Diameter, Level Order Traversal, Validate Binary Search Tree, Kth Smallest Element in a BST |

You can solve each of them in C# or JavaScript. The real-world tasks, the design patterns and the AI engineer path are in C#.

Each problem has edge cases, and most have a large input that is too slow for a brute-force solution. In the
binary search lesson only Koko Eating Bananas has one: a single search that reads every number still takes well
under a millisecond, so tests can't tell O(n) from O(log n) there. Your complexity answer and the review can: Submit
compares each complexity box with the best solution and turns it green, or red with the expected answer under it.
Car Fleet has none either: sorting is needed anyway, and the rest is one pass. In the linked list lesson, the
middle, cycle and n-th-from-the-end problems have none: counting the nodes first is O(n) too, so only your answer
and the review can tell one pass from two. In the trees lesson only Diameter and Kth Smallest have one: the other
solutions visit each node once anyway.

Linked lists use `ListNode` (`val` and `next`), defined for you as on LeetCode. Tests and your own tests write a
list as an array, such as `[1, 2, 3]`, and the debugger shows it as `1 → 2 → 3`.

Trees use `TreeNode` (`val`, `left` and `right`), also defined for you. A tree is written level by level, with `null`
for a missing child, such as `[3, 9, 20, null, null, 15, 7]`, and Debug and Simulate draw it.

**Pattern guide** (in the menu on the left; ☰ at its top shows or hides the names next to the icons): for each lesson, how to spot the pattern, the steps from
the question to the code, how it changes from problem to problem, common mistakes, and a code template (hidden
until you open it). Each problem links to its lesson's guide, except while it's told as an interview story.

**Name the pattern** (in the same list): a quiz without code. You read a problem as an interview story and pick the
pattern that fits, with the keys 1 to 8 or a click. Then you see what gives it away, why your pick doesn't fit, or how it
compares when it works too. A round has 10 questions with the patterns mixed, and the ones you missed come back first, as
a different story. Ask about problems you've solved, or about all of them. Problems due for review are left out, so the
quiz can't spoil a review.

**Real-world tasks** (at the end of the problem list): write one method inside a small project, as you would at work.
The project's other files are tabs above the editor, read-only, and suggestions know their types.

| Task | What you write |
|---|---|
| Log summary | a report of each service's errors, from log lines |
| Order pricing | the price of an order, with discounts, a coupon and shipping |
| Room booking | accept or refuse a booking, with opening hours and breaks between bookings |
| Rate limiter | allow each user a limited number of requests in any window of time |

They have hints, hidden tests, follow-up questions and reviews like the other problems, but no trace table or
complexities. Ask your tutor to review your code like a pull request.

**Design patterns** (choose them in the menu): an overview, then a page for each of 16 patterns: Singleton,
Factory, Builder, Adapter, Decorator, Facade, Proxy, Composite, Strategy, Observer, Command, Template Method, State,
Chain of Responsibility, Dependency injection and Repository. Each page says what problem the pattern solves, when to
use it and when not to, shows a small C# example, lists where .NET uses it and the common mistakes, and ends with an
interview question with its key points (hidden until you open them). Every example compiles.

**Architectures** (choose them in the menu): an overview with advice on how to choose, then a page for each of 12:
layered (N-tier), IDesign (The Method), domain-driven design, hexagonal, onion, Clean Architecture, vertical slice,
modular monolith, microservices, CQRS, event sourcing and event-driven. Each page says who created it and when, with
links to the original articles, explains the idea with a picture, the folders and a C# example that compiles, and says
when to use it, what goes wrong and what an interviewer may ask.

**AI engineer path** (choose it in the menu): learn to build software on top of AI models, one stage at
a time. Each stage has a short lesson, tasks to build in C# and interview questions. The tasks use small stand-ins for the
AI model, so you need no account or API key.

| Stage | What you build |
|---|---|
| Answers from documents (RAG) | split articles into chunks, then find the right ones for a question, respecting who may read them |
| Calling a model | choose which part of a long chat to send, then turn a model's messy reply into a valid object |
| Tools and agents | the loop that runs the tools a model asks for, with approval and a step limit, then a refund tool that checks what the model asks |
| Evals | score a feature on a test set, per category, then a release gate that blocks a prompt that is worse, breaks a critical case or costs more |
| Production and safety | a model client with retries, a fallback model and a daily budget, then a guard that checks every reply before the customer sees it |

**Labs with a real model** (in the AI engineer path, optional): write the prompt as well as the code, and a real model
answers. The first one, **Ticket sorter** in the "Calling a model" stage, sorts customer messages for a shop. **Run the
examples** shows what the model said to each message; **Submit** adds hidden examples and compares your score with the
pass mark, because a model's answers vary. A lab runs Claude Code (`claude`) on your computer, with your own account and
no API key: install it and sign in once, as for the [tutor](#practice-with-an-ai-tutor). Every example is at least one
model call and counts toward your plan's limits; Haiku, the first model in the list, is the lightest. Labs aren't part of the
review schedule, and need the downloaded version, not Docker.

**AI questions** (choose them in the menu): 68 questions in thirteen subjects: using AI at work,
how LLMs work, building with LLMs, designing AI features, safety and risk, your experience with AI, agents,
AI in production, RAG in depth, model calls in depth, agents in depth, evals in depth, and production in depth. **Subject** narrows the list to one of them. Write your answer, then **Show key points**
to compare, and ask your tutor in the chat to check it.

**System design**: 10 questions, such as a URL shortener, a rate limiter, checkout with payments, and a
logging pipeline. Each answer has a **diagram**: add typed boxes (client, load balancer, service, database,
cache, queue, storage, external, note), drag them into place, and drag from the blue dot on a box to another
box to draw an arrow. Click a box or arrow to name it; Delete removes it. Then explain the design in writing.
The tutor reviews the diagram's boxes and arrows together with your explanation.

**Answer again** empties an answer so you can write it from memory, and keeps the old one, with the tutor's feedback on it,
under **Earlier answers**. You can bring it back. The button above the list does the same for a whole subject. Answers are
never emptied by themselves.

## Get started

### Download (nothing to install)

1. From [Releases](https://github.com/BennyReznik/InterviewPractice/releases), download the zip for your
   system: `win-x64` (Windows), `osx-arm64` (Mac with Apple silicon) or `linux-x64`. There's no download for
   Intel Macs yet; use [Docker](#docker) there.
2. Unzip it anywhere you can write to, such as your Documents folder.
3. Run **InterviewPractice** (`InterviewPractice.exe` on Windows; `./InterviewPractice` in a terminal on Mac and
   Linux). Your browser opens http://localhost:5191. When you close that page, InterviewPractice stops by itself (after
   10 seconds, so reloading the page or opening a second tab is fine). On Windows no other window opens; starting it
   again while it runs just opens its page.

Everything it needs is inside the folder: .NET, the C# compiler, a JavaScript engine and the editor. It works offline. Your work is
saved outside the app's folder, so every version finds it: **Documents\InterviewPractice** on Windows and
**~/InterviewPractice** on Mac and Linux. The page says where the first time it opens.

**Updating:** when a new version is out, the page says so at the top. (When it starts, and every 6 hours while it
runs, the app asks GitHub for the latest release; nothing about you or your work is sent. Offline, there's simply
no notice.) Press **Update now**:
the app downloads the new version, checks it against the SHA-256 that GitHub lists for the file, unzips it next to
the current one (as `InterviewPractice-{version}`), and starts it. The page reloads into the new version with your
progress, and the old version's folder goes to the Recycle Bin (Windows) or the Trash (Mac), or is deleted (Linux).
Only a folder that holds just the app is removed; one with anything else in it stays where it is.
**⚙ Settings** (at the bottom of the left menu) chooses another folder for new versions, or keeps the old version.

Updating by hand also works: unzip the new version anywhere and start it. If an older version is still running,
it stops and the new one takes its place (from version 1.9; with an older one, close its page first). You can
delete the old folder. Coming from version 1.5 or older? See [Coming from an older version](#coming-from-an-older-version).

The program isn't signed, so the first time:
- **Windows** may show "Windows protected your PC": choose **More info → Run anyway**.
- **macOS** may say it can't be opened: go to **System Settings → Privacy & Security** and choose **Open Anyway**.
  Or run `xattr -dr com.apple.quarantine InterviewPractice` in the folder.

Options: `--no-browser` doesn't open the browser (and keeps running until you close the window it opens on Windows, or
press Ctrl+C); `--keep-running`
keeps it running after you close the page, for example while an AI app uses the tutor tools; `--urls http://localhost:6000` uses another port.

### Docker

If you'd rather run your code in an isolated container, you need [Docker Desktop](https://www.docker.com/products/docker-desktop/) and Git:

```powershell
git clone https://github.com/BennyReznik/InterviewPractice.git
cd InterviewPractice
docker compose up -d --build
```

Open http://localhost:5190 (the downloaded version uses 5191, so both can run at once). Stop it with `docker compose down`. Your work stays in `work/`, which is never committed.
The first build downloads the .NET and Node images and takes a few minutes. After that the app works offline.

## Use

- **The editor starts covered** on a new problem or a review, so you read the problem and plan first, as in an
  interview. **Start solving** uncovers it and starts the timer; until then the timer waits, and Run, Submit and
  Debug are off. It stays uncovered for that attempt, and an attempt that already has code starts uncovered.
- **Run tests** (Ctrl+Enter) runs the visible tests.
- **The right panel starts masked** on a new problem or a review, because the trace prompt, the column guide and the
  follow-up questions can give the method away. **Show details** uncovers it; so does running your code or feedback
  from your AI tutor. Hints appear above the mask without uncovering it. **Hide details**, at the top of the panel, covers it again. Your choice is
  kept for that attempt.
- **The arrow bar** on the right panel's left edge folds the panel (results, trace, questions) away to give the
  editor more room, and brings it back. Hover over it to see how much of the panel you've filled in (complexities, trace
  rows, follow-up answers); the total is also above the complexities. Running,
  debugging or asking for a hint opens it again, because their results appear there.
- **Submit** also runs edge cases and large inputs. It needs both complexities and a filled-in trace table (unless you skip the trace, below).
- Each test has 2 seconds, so an infinite loop shows "Time limit exceeded".
- Large inputs expose big differences such as O(n) and O(n²). They don't prove a Big-O.
- **Trace table**: fill in what your code does on a small example, step by step. It finds most bugs before you run anything.
  "What goes in each column?" (or hovering over a column name) says what each column wants.
- **Hint**, **Simulate** and **Debug** are at the top of the right panel. **More**, in the top bar, has Random question,
  Restart timer, Reset code and the Suggestions checkbox.
- **Debug** runs one test and records every step, so you can move forward and back (Alt+← and Alt+→) and watch the variables change.
  They are drawn as a picture, like the simulation below, or as a plain list ("Show as a list").
- **Simulate** plays the reference solution on an example, step by step: arrays and strings as cells with their pointers
  (i, j, left, right…) under them, maps as tables, with a few words on what each variable is. Each step says what changed, and what the solution does next and why. Play it, or step with ← and →.
  The code stays hidden unless you ask for it; then every line has its explanation under it. Watching counts as help when "How did it go?" asks, and showing the code
  counts as seeing the solution. Real-world tasks have no simulation.
- **Solutions** shows several ways to solve the problem, from brute force to the best one: the idea, the time and space, the code in your
  language, whether it passes the large tests, and how to do better. They open one at a time. A slower one counts as help, and one as fast as the
  best solution counts as seeing the solution. After you solve the problem they're all open and nothing counts. Real-world tasks have none.
- **Problem description / Interview version**, the switch at the top of the description: the interview version
  tells the problem as an interviewer might, as a story about orders, songs or temperatures, with less detail.
  Ask your questions and name the pattern, then switch back to check. The app remembers your choice.
  **Random question** opens a random problem as a story with its name hidden, until you switch to the description.
- **Hint** shows up to three hints, one at a time, each saying more than the last. Each one asks first,
  because a hint gives away part of the solution. Hints you use are saved with your attempt.
- **Questions to answer** are the follow-up questions an interviewer asks after you solve a problem, such as
  why a step is safe or what changes with different input. Write your answers in the app; the AI tutor checks them.
  They're optional, but a solved problem shows a reminder while any are unanswered, and the timer stops only when they're
  answered or skipped.
- **Skip trace and questions**, under the complexities, hides the trace table and the follow-up questions for this
  attempt, so Submit needs only the code and the complexities, and the AI tutor doesn't ask for them. **Show trace
  and questions** brings them back. A review starts with them again. In a real-world task it skips only the questions.
- **Own tests** run your inputs and compare the result with your prediction. They never decide whether a solution passes.
- **Reviews** come back with growing gaps: 3 days after the first solve, then 4, 10, 20 and 30 days after each review, then every 60 days. Opening a due problem gives you a blank editor; the old solution is kept in `attempts/`.
- **How did it go?** appears after a passing submit, and decides when the problem comes back. **From memory**: the gap
  grows. **With help**: the same gap again. **Saw the solution**: tomorrow, and the gaps start over. In a review, the app
  suggests With help if you used a hint, opened your note or had 3 failed runs (compile errors don't count). It can't
  know that you read a solution elsewhere, so choose that one yourself. You can change the answer until the end of the
  day. A first solve has two choices: **Solved it myself** (3 days) and **Saw the solution**.
- **What went wrong?** is a one-line note to yourself after a solve, such as "forgot to skip duplicates". The next review
  says you left one but hides it until you pass. **Show my note** opens it sooner, and counts as help, like a hint. Your AI
  tutor doesn't get it during a review either, unless you opened it. You can write, change or clear it on any
  solved problem until its next review starts.
- **Next problem** appears after a passing submit and opens the next unsolved problem in lesson order.
- **Timer** counts while the tab is open, from **Start solving** on; **Pause** stops it. It stops by itself at **Submit** when
  everything is right: all the tests pass, both complexities are right, and so are the trace table and the answers to the
  questions. If you skipped the trace and questions, they don't count. An AI has to check the trace and the answers, so the timer
  is held at the time of Submit until it does. The downloaded version asks the AI you chose in the chat (Claude Code, Codex
  or Gemini) by itself, which sends it your submission. In Docker, type "review" to your AI tutor. If something is wrong,
  the timer goes on from there. **Resume** goes on without waiting, and **Restart timer** starts from zero.
- **Language**, above the editor, switches the problem between C# and JavaScript. Each language keeps its own code; the notes,
  the trace and the time stay as they are. New problems and reviews open in the language you chose last. JavaScript runs in
  [Jint](https://github.com/sebastienros/jint), which has the modern language (classes, `Map`, `Set`, arrow functions, destructuring) but not Node.js or
  the browser. It's slower than Node.js, so a test may take 3 seconds instead of 2. Suggestions, errors as you type, renaming and
  formatting work in both.
- **Suggestions** come from the C# compiler (in JavaScript, from the editor's own TypeScript service): members of the right type after a dot, parameter hints after `(`, and errors underlined as you type. Turn the checkbox off to practice without help, as in most interviews.
- **Snippets**, as in Visual Studio: type `fo`, pick `for` and press Tab (or type `for` and press Tab) to get the whole loop, then Tab moves between the parts to fill in. There are `for`, `forr` (from the end), `foreach`, `while`, `do`, `if`, `else`, `switch` and `cw` (`Console.WriteLine`); in JavaScript `forof` instead of `foreach`, and `cl` (`console.log`). They're off with the Suggestions checkbox.
- **Rename**, as in Visual Studio: put the cursor on a variable, parameter or method of yours and press **F2** (or
  Ctrl+R, Ctrl+R), type the new name and press Enter. Every use changes, and a different variable with the same
  name elsewhere, such as a second loop's `i`, is left alone. Names from .NET such as `Math`, the method the tests
  call, and a new name that's already in use are refused, with the reason.
- **Format the code**, as in Visual Studio: **Ctrl+K, Ctrl+D** (or Shift+Alt+F) fixes the indentation, puts braces on
  their own lines and adds spaces around operators, the way Visual Studio lays out C#. In JavaScript the braces stay at the end of the line. Ctrl+Z undoes it.
- `Console.WriteLine` and `console.log` output is shown under each test.
- **📅 Daily summary** (in the menu) shows a day of practice: what you solved from memory, where you needed help and why,
  your mistakes in the pattern quiz, and what's due by tomorrow. ← and → open other days. An AI agent can add pitfalls and
  advice: ask it for the "daily summary". To get it on your phone, see [below](#the-daily-summary-on-your-phone).
- **⚙ Settings**, at the bottom of the left menu (or the version under it), holds the language, the editor's
  text size (also A− and A+ at the editor's bottom right), the AI tutor, read aloud and, in the downloaded version,
  updates. Each choice applies at once.
- **Language** (in Settings) switches the app between English and Hebrew (right to left).
  In Hebrew the menus, buttons and messages, the pattern guide, the design patterns and the AI engineer path are in
  Hebrew, and the tutor answers in Hebrew with the technical terms in English. Problems, hints, written questions and
  code stay in English, as in most interviews. The app remembers your choice.
- **🔊 Read aloud**: the button on the problem, on each guide page and section, on a written question and under each
  of the tutor's replies reads it with your browser's own voices (nothing is sent anywhere). Hebrew sentences get a
  Hebrew voice and English ones an English voice, and code isn't read. **Read aloud** in Settings chooses the
  voices and the speed. Edge has the most natural voices, Hebrew included; other browsers use the voices installed in
  your system (in Windows: Settings → Time & language → Speech → Add voices).

## Practice with an AI tutor

Your AI tutor reviews your work: code, trace table, complexities, follow-up answers, AI answers and design
diagrams. The app has no AI of its own and needs no API key: it uses an AI tool you already have, with your own account.
Claude Code needs a paid Claude plan and Codex CLI a ChatGPT plan; Gemini CLI has a free tier with a Google account,
so it's the easiest way to try the tutor. **The tutor is optional:** everything else works without it.

### Chat with your tutor in the app

**Ask your tutor** (at the top right) opens a chat about the problem or question that's open: ask
for a hint, why a test fails, or "check my solution", or press one of the examples. Until the tutor has answered
once, the button has a blue dot and a **Start here** box points at it (**Not now** hides the box).
**Pin to bottom** moves the chat below the page at full width, which is easier for reading long reviews; drag its
top edge to change its height. The app remembers both.

The app runs your AI's own command-line tool on your computer: Claude Code (`claude`), Codex CLI (`codex`) or
Gemini CLI (`gemini`). Choose yours at the top of the chat: one that isn't installed yet is marked, and choosing it
shows how to install it and sign in once in a terminal (then **Check again**). Once it works, the chat shows its
name; **Switch** chooses another. **AI tutor** in Settings makes the same choice.

Your work goes into each message: the problem, your code, your newest run, your complexities, trace and
answers (or your written answer and diagram). The agent runs in an empty folder.

- **Claude Code** answers word by word, and the chat shows what it's doing. It gets this app's tutor tools and
  no others (`--tools ""`, only this app's MCP server), except `save_feedback`: its review stays in the chat, so
  it doesn't show twice.
- **Codex** (a read-only sandbox) and **Gemini** (nothing runs without approval) answer in one piece, without tools.

**Stop** ends an answer early. Each problem keeps its own conversation in your browser; **Clear** starts a new
one. An answer can take a few seconds, because each message starts the agent afresh. The chat works in the
downloaded version, not in Docker.

### Connect another AI app

To use your AI app's own window instead, such as Claude Desktop, Copilot in VS Code or Cursor, press **Connect
another AI app** in the chat. Choose the app you use, then **Set it up**. The app is an [MCP](https://modelcontextprotocol.io)
server, and it registers itself with your agent: it adds an `interview-practice` entry to the agent's MCP settings
(other entries stay, and a backup of the file is kept) or runs the agent's own setup command. Restart the agent afterwards.

| Agent | What Set it up does |
|---|---|
| Claude Code | runs `claude mcp add --transport http --scope user interview-practice http://localhost:5191/mcp` (5190 with Docker) |
| Claude Desktop | adds the program (`InterviewPractice mcp`) to `claude_desktop_config.json` |
| VS Code (GitHub Copilot) | adds the address to `~/.copilot/mcp-config.json` |
| Codex CLI | adds `[mcp_servers.interview-practice]` to `~/.codex/config.toml` |
| Gemini CLI | adds the address to `~/.gemini/settings.json` |
| Devin Desktop (formerly Windsurf) | adds the address to Devin's `mcp_config.json` |
| Cursor, older Windsurf, others | shows the steps: add an MCP server with the address `http://localhost:5191/mcp` (`5190` with Docker) |

Automatic setup works in the downloaded version. With Docker the app can't reach your home folder, so it shows the
steps for every agent. Each "Do it yourself" section shows exactly what would be added.

Then run your code, or write an answer to a written question, and tell the agent: *"Review my latest answer
in InterviewPractice."* It reads your work with `get_latest`, and its review appears under your results or answer.

The tools: `get_review_guide` (how to review), `get_latest`, `list_items`, `get_coding_problem`,
`get_written_answer`, and `save_feedback`.

**Without MCP:** run an agent such as Claude Code in this folder. It reads `AGENTS.md` (Claude Code reads it
through `CLAUDE.md`). Type **review** after a run, or **hint** when you're stuck.

`verify/` contains reference solutions. Don't open it if you want to solve the problems yourself. The app ships the passing ones
in `solutions/`, for the simulation and **Solutions**.

## The daily summary on your phone

A Telegram bot can send you the daily summary, for free. In **⚙ Settings**, under **Daily summary on your phone**:

1. Choose **Connect Telegram**, scan the QR code with your phone, and press **Start** in the bot's chat. With Telegram on this
   computer, open the link instead. Sending the bot the code from Settings works too.
2. Choose the time. **Send today's summary now** tries it at once.

It comes also when your computer is off: the app uploads the messages of the next 7 days, as they'd be without more
practice, and again when something changes. A small server sends each one at its time. The message is in English.

**What the server keeps:** your Telegram chat's number, a hash of your app's key, the day of the last summary, and the messages
until they're sent. They name the problems you practiced and those that are due, and hold an AI's advice if there is any.
Your code and your answers aren't sent. **Disconnect** in Settings, or `/stop` in the bot's chat, deletes all of it. So does
blocking the bot, or not using the app for 90 days. Deleted data can stay in the database's backups (D1 Time Travel) for up to 7
more days; then it's gone.

### With your own bot

Then nothing goes through that server, but the app has to be running at the time you choose; if it wasn't, the summary comes when it
starts. Under **Use your own bot instead**:

1. In Telegram, open [@BotFather](https://t.me/BotFather), send `/newbot`, and choose a name and a username for your bot.
2. Paste the token it gives you into Settings and choose **Connect**. The token is the bot's password: it's saved only in
   `work/telegram.json`, and the page never shows it again.
3. Press **Start** in the bot's chat, through the link or by sending the bot the code from Settings.

How it works, if you're new to bots: a bot is an account that a program controls by calling Telegram's
[Bot API](https://core.telegram.org/bots/api) with the token. The app uses three calls: `getMe` (which bot is this token
for?), `getUpdates` (has anyone written to it?) and `sendMessage`. A bot can't write to you first and doesn't see your phone
number. Your message with the code tells the app your chat's id, and it only ever writes there. The code is in
`src/Summary/`.

**"The connection … isn't trusted", in Docker:** some antivirus programs (such as Avast) and company networks
re-sign HTTPS traffic with their own certificate. Your system trusts it, but a container doesn't. Either exclude
`api.telegram.org` and `workers.dev` in that program, or save its root certificate as a PEM file (`.crt`) in a `certs` folder next to
`docker-compose.yml`, and run `docker compose up -d` again. Only the website's container then trusts it. Git ignores the folder.
On Windows, `certmgr.msc` can export it: Trusted Root Certification Authorities → Certificates → All Tasks → Export → Base-64.

### The server

The `cloudflare` folder has the server: a [Cloudflare Worker](https://developers.cloudflare.com/workers/) with a small
database (D1), within the free plan. Telegram calls it when someone writes to the bot (a "webhook"), and every minute it sends
the messages that are due. Each app has its own key, which writes only to the chat that pressed Start for it. `npm ci` and
`npm test` check it on your computer, with a stand-in for Telegram.

To run one of your own, with a bot of its own (Telegram gives a bot's messages either to a server or to an app, not to both):

1. `npm ci`, then `npx wrangler login`.
2. `npm run deploy` creates the Worker and its database, and shows its address. `npm run database` creates the tables.
3. `npx wrangler secret put TELEGRAM_TOKEN`, and paste the bot's token.
4. Start the app with the environment variable `SUMMARY_SERVICE` set to the address. With Docker, put it in a file named `.env`.

## Coming from an older version

Version 1.5 or older kept the work in a `work` folder next to the program. The first start of a newer version looks
for that folder nearby (next to it, in the folders around it and, on Windows, in Downloads, Desktop and Documents)
and copies the newest one it finds. The old copy is left as it was. If it can't find it, copy the contents of the
old `work` folder into the work folder (see [Download](#download-nothing-to-install)) yourself, with the app closed.

## Files

| Path | Contents |
|---|---|
| `work/{problem}/Solution.cs`, `Solution.js` | your current code in each language |
| `work/{problem}/notes.json` | your complexities, trace table, answers, own tests and time |
| `work/{problem}/review.json` | when the problem is due for review |
| `work/{problem}/mistake.json` | your note on what went wrong, for the next review |
| `work/{problem}/attempts/` | every submission with its results |
| `work/labs/` | your code and scores in the labs with a real model |
| `work/quiz.json` | how each problem went in the pattern quiz |
| `work/latest.json` | the latest run, or the latest written answer you saved |
| `work/ai/{id}.json` | your answer to an AI question |
| `work/design/{id}.json` | your design answer and diagram |
| `work/ai/earlier/`, `work/design/earlier/` | your answers from before **Answer again**, with the tutor's feedback on them |
| `work/feedback/` | feedback from your AI tutor |
| `work/summary/{date}.json` | an AI agent's advice on that day of practice |
| `work/telegram.json` | your Telegram bot's token, your chat, the sending time and the key for the summary server. Don't share this file |
| `work/agent.json` | when your AI tutor first answered; until then **Ask your tutor** is pointed out |
| `work/logs/` | a log file per day, kept for 14 days: runs and results, reviews, AI agent calls, warnings and errors (never your code or answers) |
| `cloudflare/` | the server that sends the daily summary |
| `questions/` | written questions and their key points |
| `problems/` | descriptions, starter code and tests |
| `verify/` | reference and known-bad solutions |
| `src/Web/` | the website's endpoints |
| `src/Coding/` | coding problems: running and judging code, the debugger, editor help, review schedules |
| `src/Labs/` | the labs: running your code against a real model, and scoring it |
| `src/Written/` | written questions and diagrams |
| `src/Tutor/` | the AI tutor: MCP tools, agent setup, the chat window |
| `src/Storage/` | the work folder and the log files |
| `src/Program.cs`, `src/Verify.cs` | how the app starts, and the checks (`docker compose run --rm verify`) |

## Add a problem

1. Add `problems/{id}.json`, copying an existing one. `order` sets its place within the lesson. `compare` is `exact`, `unordered`, `unordered-groups`, or `close` (numbers within 0.00001, for averages).
   For problems that change an argument in place, set `resultArg` to its position. A `ListNode` parameter or result
   is written as an array, and a `TreeNode` one level by level; with `"cycle": true`, each test ends with `pos`, and the first list's last node links back to node `pos` (-1: none). Give each trace column a description in `traceHelp`. Add at least two interview `variants`: the same problem as a story,
   ending with "In the code:" and what the parameters mean. Add at least two follow-up `questions` and two `hints`, from a small nudge to the main idea.
   Don't name the pattern in the stories. For the pattern quiz, `pattern` says `why` the lesson's pattern fits, which other lessons `also` solve it
   and why tempting ones do `not` fit.
   For a new lesson, add its pattern to `src/wwwroot/patterns.json`; a new problem can get a row in its lesson's `variations`.
   The JavaScript version comes from the C# starter: the types go into a comment, and `TwoSum` becomes `twoSum`. If a hint or question
   names a C# type or method, write the JavaScript one under `js` (by number, from 0); `js` can also have its own `starter` and `description`.
2. For a large input, add a generator in `src/Coding/Problems.cs` and list it under `generated`.
3. Add `verify/{id}.reference.passed.cs` and `verify/{id}.reference.passed.js` (one statement to a line: the simulation shows it), and at least one bad solution named for the status it should get
   (`wrong-answer`, `time-limit`, `runtime-error` or `compile-error`), so the checks know the tests can catch mistakes.
   Explain the reference solution under `simulation`: `lines` says what each line does and why, by its number in the code the simulation shows
   (`csharp` and `javascript`), and `names` what each variable is. The checks list any line or variable you missed.
   Under `solutions`, list the ways to solve it from brute force to the best one: `name`, `time`, `space`, `idea`, and `better` (what the next one
   improves; not for the last). Each has its code in `verify/{id}.way-{label}.{passed or time-limit}.cs` and `.js`, with the label in `way`; the
   reference solution is in the list too, without `way`.
4. Check everything:

```powershell
docker compose build
docker compose run --rm verify
```

## Add a real-world task

Add a folder `problems/projects/{id}-{slug}/`, copying an existing one. Use an id from 9001 to 9099.

- The `.cs` file you write in, as it looks at the start, with `throw new NotImplementedException();` in the method.
- The other `.cs` files, shown read-only.
- `Tests.cs`, hidden: `TaskTests.Run` takes the test's `args`, builds the project's objects, calls the method and returns the result.
  Objects are written as JSON, with names such as `customerId` and enum values as text.
- `task.json`: the title, description, `tests`, `questions` and `hints` as in a problem. `project` names the file to `edit`, the other `files` in
  the order to show them, and the names to `keep`, which the tests use and the editor won't rename.

For a task of the AI engineer path, set `lesson` to its stage in `src/wwwroot/ai-path.json`, and list the task's id there
(ids 91xx for the first stage, 92xx for the second, and so on). The stage also lists the ids of its questions from `questions/ai.json`.

Then add solutions in `verify/` and run the checks, as for a problem (steps 3 and 4 above).

## Add a lab with a real model

Add a folder `problems/labs/{id}-{slug}/`, copying an existing one, and list its id under `labs` in its stage in
`src/wwwroot/ai-path.json` and `ai-path.he.json`. It has the same `.cs` files as a real-world task; `Tests.cs` passes the model calls to the app through `Ask`.
`lab.json` has the description, the hints, `passMark`, `maxCalls` (for one example) and the `cases`: a message, the right
answer, what makes it interesting (`about`), and `hidden` for the ones only Submit uses. Make sure the description's rules decide every
case. Put a reference solution in `verify/labs/`, and run the lab with it a few times to choose the pass mark. The checks use
scripted answers and never call a real model.

## Checks

`docker compose run --rm verify` runs every check, in a container with no network, read-only files and limited memory:

- each solution in `verify/` gets the status in its name, every problem has a passing reference and a known-bad solution
- unit checks: review schedules, own tests, editor help, agent setup, the chat's agent commands
- the website as the page uses it: it starts in the same process, on a free port with a scratch work folder, and the
  checks run, submit, debug, save answers, start reviews, call the MCP tools and refuse other websites' requests

If the build can't download NuGet packages, because an antivirus re-signs HTTPS traffic, put the `.nupkg` files (every package the
project uses, also indirectly) in a `packages` folder next to the `Dockerfile`. The build then uses only those.

A check that crashes is reported as failed, with why, and the rest still run.

GitHub Actions runs them on every push to `main` and every pull request (`.github/workflows/checks.yml`). It also
starts the Docker version and runs a solution through the runner container.

## Make a release

Push a version tag. GitHub Actions runs the checks, and only if they pass builds the zips on Windows, macOS and
Linux. Each zip is unzipped and started on its own system and has to run a solution; one that fails isn't
published. Then the zips are attached to a release:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

To build a Windows or Linux zip yourself, with only Docker: `docker build --target release --build-arg RID=win-x64 --output dist .`

To test a zip on its own system, with PowerShell 7: `pwsh .github/test-download.ps1 -Zip dist/InterviewPractice-win-x64.zip`

The version number in the program comes from the tag (`v1.2.1` gives 1.2.1). The Windows program is signed
through SignPath once it's set up: the release then waits until an approver approves the signing request on
SignPath. Until the repository has the `SIGNPATH_ORGANIZATION_ID` variable, the release isn't signed. Setting it
up: [.signpath/README.md](.signpath/README.md).

## Code signing policy

The downloads aren't signed yet. The release is ready to sign the Windows program with free code signing from
SignPath Foundation; once that's set up: Free code signing provided by [SignPath.io](https://about.signpath.io),
certificate by [SignPath Foundation](https://signpath.org).

- Committers and reviewers: [the repository's contributors](https://github.com/BennyReznik/InterviewPractice/graphs/contributors).
  It's a one-person project: every change is made and reviewed by the maintainer.
- Approvers: the repository's owner, [BennyReznik](https://github.com/BennyReznik).

Only programs built by GitHub Actions from this repository's source are signed, and each release is approved by
hand before it's signed.

**Privacy:** This program will not transfer any information to other networked systems unless specifically
requested by the user or the person installing or operating it, with one exception: each time it starts, the
downloaded program asks GitHub (api.github.com) whether a newer release is out. That request carries nothing about
you or your work; GitHub sees your IP address, as with any web request. It listens only on your own computer. When you
use the chat, your message and the open work go to the AI tool you chose (Claude Code, Codex CLI or Gemini CLI),
which runs with your own account under its own privacy policy. A lab with a real model sends your prompt and the lab's
example messages to Claude Code in the same way, only when you run it. An AI app you connect yourself over MCP can read
your work the same way. If you connect Telegram, the daily summary goes through Telegram, and through the
[summary server](#the-daily-summary-on-your-phone) unless you use your own bot; that section says what the server keeps.

## License

[MIT](LICENSE). It uses the [Monaco editor](https://github.com/microsoft/monaco-editor), [Roslyn](https://github.com/dotnet/roslyn),
[Jint](https://github.com/sebastienros/jint) with [Acornima](https://github.com/adams85/acornima)
and the [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk), which have their own open-source licenses (see [THIRD-PARTY-NOTICES.txt](src/THIRD-PARTY-NOTICES.txt)).

## Safety

The site listens only on this computer, and other websites can't use it. Each test runs in a separate process
with a time and memory limit. In the downloaded version that process runs on your computer like any program you
start, so it's meant for your own practice code, not code from strangers. With Docker, code runs in a container
with no internet access, a read-only file system, and limited memory, CPU and processes.
