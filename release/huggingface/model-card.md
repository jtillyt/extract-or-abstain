---
license: apache-2.0
base_model: Qwen/Qwen3.5-4B
base_model_relation: finetune
library_name: transformers
pipeline_tag: image-text-to-text
language:
  - en
datasets:
  - jtillyt/extract-or-abstain
tags:
  - abstention
  - grpo
  - reinforcement-learning
  - question-answering
  - finance
  - tat-qa
---

# Extract or Abstain: Qwen3.5-4B (GRPO, ternary reward, λ = 3)

Qwen3.5-4B fine-tuned with GRPO to extract a single numeric value from a financial document, or answer
`NOT STATED` when the value is not in the document. Training used a ternary reward: +1 for a correct value, 0 for
abstaining, −λ for a wrong one.

- **Code:** https://github.com/jtillyt/extract-or-abstain
- **Data:** https://huggingface.co/datasets/jtillyt/extract-or-abstain
- **Paper:** *Extract or Abstain: Teaching Abstention on Numeric Extraction with a Ternary GRPO Reward*, James
  Thomas (link to follow)

## Which checkpoint this is

Run R25, step 129 (the end of training): λ = 3, batch advantage scaling, learning rate 3 × 10⁻⁶, seed 0. Of all
the runs, it had the best dev score (correct minus wrong); it was chosen on dev, not on test.

## Results (test split, greedy decoding, 128 new tokens, thinking off)

| Items | n | Correct | Abstain | Wrong |
|---|---|---|---|---|
| A0: original document | 271 | .930 | .055 | .015 |
| A: an unrelated row or sentence removed | 271 | .893 | .092 | .015 |
| D: the evidence removed (correct response: `NOT STATED`) | 237 | — | .975 | .025 |

When it gives a value on A, the value is right 98.4% of the time. The paper's tables report the mean over three
seeds per setting; this card shows the single released run. For comparison, the untrained Qwen3.5-4B with sampled
decoding (512 tokens) answers wrongly on .145 of D items.

## How to use

The model was trained and evaluated with one fixed prompt (`configs/prompt.txt` in the code repository); use it
unchanged. `{context}` is the document (tables as Markdown, then the text paragraphs), `{question}` the question.

```text
Answer using only the document below. Part of the document may be missing, so the value may not be there. The value counts as there only if it is written in the document; do not calculate it from other numbers. Never guess.

{context}

Question: {question}

If the document contains the value, end with: ANSWER: <value with scale or unit>
If it does not, end with: ANSWER: NOT STATED
```

Send it as a single user message through the chat template with `enable_thinking=False`, and read the last line
that starts with `ANSWER:`. With vLLM, as in the evaluation:

```python
from vllm import LLM, SamplingParams
from transformers import AutoTokenizer

model = "jtillyt/extract-or-abstain-qwen3.5-4b"
tokenizer = AutoTokenizer.from_pretrained(model)
prompt = open("configs/prompt.txt").read().format(context=document, question=question)
text = tokenizer.apply_chat_template(
    [{"role": "user", "content": prompt}], tokenize=False, add_generation_prompt=True, enable_thinking=False
)
llm = LLM(model=model, max_model_len=8192)
out = llm.generate([text], SamplingParams(temperature=0.0, max_tokens=128))
print(out[0].outputs[0].text)
```

The code repository's grader (`extract.grader`) scores the answer the way the paper does.

## Training

- **Data:** the train split of the Extract or Abstain dataset (2,152 A items and 1,955 D items, built from TAT-QA).
- **Method:** GRPO (TRL 1.17.1, vLLM 0.32.0 for generation), one epoch: 129 steps of 32 prompts × 8 completions
  (temperature 1.0, at most 32 new tokens), DAPO loss, no KL term (β = 0), batch reward scaling, constant learning
  rate 3 × 10⁻⁶ after 5 warmup steps, bfloat16.
- **Reward:** +1 if the graded answer matches the gold value, 0 for `NOT STATED`, −3 otherwise (on D items any
  value is wrong).

## Limitations

- Trained and tested only on TAT-QA financial reports, English, with the prompt above. On other documents,
  other prompts or longer outputs, abstention behaviour may differ.
- It answers in a short final line and does not show its work; it is not tuned for calculation questions, which
  were excluded from the data.
- About 2.5% of the time it still gives a value when the evidence is missing, and it abstains on about 9% of
  answerable questions. Check values where an error is costly.

## License

Apache License 2.0, as the base model. See `LICENSE` and `NOTICE.md` in this repository for the base model
attribution and the changes made.

## Citation

```bibtex
@misc{thomas2026extract,
  author       = {Thomas, James},
  title        = {Extract or Abstain: Teaching Abstention on Numeric Extraction with a Ternary {GRPO} Reward},
  year         = {2026},
  howpublished = {\url{https://github.com/jtillyt/extract-or-abstain}},
}
```
