# Pull requests

Read this before you open or rewrite a pull request description. [AGENTS.md](../../AGENTS.md#pull-requests) holds the rules on scope and on what a public repository may name.

## Write for the reviewer

There is no template; shape the description to fit the change.

- Open with one or two sentences on what is different now and what was wrong before. A small change can be that summary and one line of proof.
- Add only what the diff cannot show:
  - the problem as whoever hit it saw it, what now behaves differently, and why it works;
  - a contract change as its consumer sees it, and who it breaks;
  - what a revert cannot undo;
  - the questions you want answered, each linked to its hunk.
- Keep prose outside tables and code under about 300 words (450 for a large PR).
- Name headings for their content, and put screenshots, or a short clip for motion or timing, beside the claim they prove.

## Show the proof

- State what works on the head commit, by behavior, and what was not verified.
- For a fix, name the test that fails without it, by the behavior it holds, and say that it fails on the base.
- Summarize a gate or test report in one sentence. Never paste its table, output, or path.
- Name a command only when it is a focused test a reviewer can rerun (a test file or filter), never a gate or wrapper.
