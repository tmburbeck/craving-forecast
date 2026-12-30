<script module lang="ts">
  let nextId = 0;
</script>

<script lang="ts">
  import { GoTos, GoToText } from '../lib/presentation';
  import { Icon } from './shared';

  interface Props {
    title: string;
    example: string;
    items: string[];
    disabled?: boolean;
    /** Saves the whole list, and says whether it went through. */
    onChange: (items: string[]) => Promise<boolean>;
  }

  let { title, example, items, disabled = false, onChange }: Props = $props();

  const id = `go-${++nextId}`;
  let typed = $state('');

  async function add(e: SubmitEvent) {
    e.preventDefault();
    const next = GoTos.tidy([...items, typed]);
    if (next.length === items.length) {
      typed = '';
      return;
    }
    if (await onChange(next)) typed = '';
  }
</script>

<section class="card stack" style="--gap:14px" aria-labelledby={id}>
  <h2 class="title" {id}>{title}</h2>
  {#if items.length > 0}
    <ul class="own">
      {#each items as item (item)}
        <li>
          <span>{item}</span>
          <button
            type="button"
            aria-label="Remove {item}"
            {disabled}
            onclick={() => onChange(items.filter((i) => i !== item))}
          >
            <Icon name="close" size={14} stroke="2.4" />
          </button>
        </li>
      {/each}
    </ul>
  {/if}
  {#if items.length >= GoTos.most}
    <p class="small muted">{GoToText.full}</p>
  {:else}
    <form class="add" onsubmit={add}>
      <input
        aria-labelledby={id}
        placeholder={example}
        maxlength={GoTos.longest}
        autocomplete="off"
        enterkeyhint="done"
        bind:value={typed}
      />
      <button type="submit" class="pill" disabled={disabled || !typed.trim()}>Add</button>
    </form>
  {/if}
</section>
