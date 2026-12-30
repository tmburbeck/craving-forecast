<script lang="ts">
  import Icon from './Icon.svelte';

  interface Props {
    size?: number;
  }

  let { size = 30 }: Props = $props();
</script>

<span
  class="tile"
  style="width:{size}px;height:{size}px;border-radius:48% 52% 46% 54% / 54% 48% 52% 46%"
>
  <Icon name="sprout" size={Math.floor((size * 3) / 5)} stroke={size >= 60 ? '1.6' : '2'} />
</span>
