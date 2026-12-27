Here are some basic guidelines.

Coding:
1. Keep it simple, stupid: Easy to understand code is best, reject and return early. Over-engineering is bad.
1. You aren't gonna need it: Avoid building what you don't need now. Eliminate dead code.
1. Single Responsibility / Separation of Concerns: Each system, module, class and function should have one job.
1. Don't repeat yourself: Check and utilize existing functions and constants. Read files thoroughly before creating new functions. 
1. Comments: Let clear code show what happens; comments, why.
1. No fallbacks: Functions should have clear invariants and constraints. If inputs fail invariants and constraints, fail early instead of having fallbacks. 
1. Always lint.

Coding Style:
1. Consistency & Reuse: Examine existing patterns, utilities, and architecture before writing new code.
1. Consistent Api: Maintain uniform parameter orders and return structures.
1. Consistent Names: Follow established patterns.

Testing:
1. Tautological tests are evil.
1. No cheating: Tests must be accurate, reflect real usage and be designed to reveal flaws.
1. Purposeful: Each test must have a purpose and test something different. Avoid repeated and useless tests.
1. Helpful: Provide verbose meaningful debugging output.