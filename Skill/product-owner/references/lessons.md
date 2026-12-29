# Lessons: product-owner

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

- **A decision that changes a value names the story that carries it out.** Check: when "Affects" lists a value the product already
  has, grep the code, the settings and the migrations for it, and put the change in a story or a bug that is open now.
  *(BUG-041, 2026-12-27: DEC-072 settled eight values and named documents only; three stayed as they were for four days)*
