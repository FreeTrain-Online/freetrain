<script lang="ts">let {pole=false,slope=false,bridge=false,girder=false,garage=false,tunnel=false}:{pole?:boolean;slope?:boolean;bridge?:boolean;girder?:boolean;garage?:boolean;tunnel?:boolean}=$props();</script>
<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
  {#if pole}
    <path d="m14 2-10 12h7l-1 8L21 9h-8Z" fill="#ffd24a" stroke-width="2.2"/>
  {:else if garage}
    <path d="M3 21V8l9-6 9 6v13M7 21V10h10v11M9 21l1-7m5 7-1-7M9 18h6M10 15h4"/>
  {:else if tunnel}
    <path d="M3 20V11a9 9 0 0 1 18 0v9h-4v-9a5 5 0 0 0-10 0v9Z"/><path d="m8 22 3-8m5 8-3-8M8 18h8M9 15h6"/>
  {:else if girder}
    <path d="M2 7h20M2 11h20M4 7l4 4 4-4 4 4 4-4M6 12v9m12-9v9M3 21h6m6 0h6" />
  {:else if bridge}
    <g stroke-linecap="butt" stroke-linejoin="miter" stroke-miterlimit="1.5">
      <path d="M2 14h20M3 5h18M3 4.1v10.8M21 4.1v10.8M3 5l6 9 6-9 6 9" />
      <path fill="currentColor" stroke="none" fill-rule="evenodd" d="M2.1 14.9h4.5V22H2.1zM3.6 16.5h1.5V18H3.6zM3.6 19.5h1.5V21H3.6zM17.4 14.9h4.5V22h-4.5zM18.9 16.5h1.5V18h-1.5zM18.9 19.5h1.5V21h-1.5z" />
    </g>
  {:else if slope}
    <path d="M2 16h4L18 6h4M2 19h4L18 9h4" />
    <path d="M10 16v5M15 12v9M20 9v12M2 21h20" />
  {:else}
    <path d="M8.3 6h7.4M7.4 10h9.2M6.3 15h11.4M5.2 20h13.6" />
    <path d="M9.5 3 6 21M14.5 3 18 21" />
  {/if}
</svg>

<style>
  svg { display: block; width: 24px; height: 24px; margin: auto; }
</style>
