# Points this terminal at one of the two comparison clusters. Source it, do not run it:
#   source scripts/use.sh before
#   source scripts/use.sh after
# Works in bash and zsh. It does not source lib.sh, because that would turn on "set -e" in your shell.

if [ -n "${ZSH_VERSION:-}" ]; then
  eval '_shop_file="${(%):-%x}"' # zsh only, and bash could not parse it
else
  _shop_file="${BASH_SOURCE[0]}"
  if [ "$_shop_file" = "$0" ]; then
    echo "Source this file instead: source scripts/use.sh before|after" >&2
    exit 1
  fi
fi

case "${1:-}" in
  before | after) ;;
  *)
    echo "Usage: source scripts/use.sh before|after" >&2
    return 1
    ;;
esac

_shop_root="$(cd -- "$(dirname -- "$_shop_file")/.." >/dev/null && pwd)" || return 1

# Take the old label off first, so switching sides never shows two.
PS1="${PS1:-}"
PS1="${PS1#"${_shop_label:-}"}"

if [ "$1" = before ]; then
  export CLUSTER=shop-before URL=http://localhost:8090 KIND_CONFIG="$_shop_root/infra/kind-config-before.yaml"
  _shop_name=BEFORE _shop_ansi=41 _shop_color=red
else
  export CLUSTER=shop-after URL=http://localhost:8080 KIND_CONFIG="$_shop_root/infra/kind-config.yaml"
  _shop_name=AFTER _shop_ansi=42 _shop_color=green
fi

if [ -n "${ZSH_VERSION:-}" ]; then
  _shop_label="%B%F{white}%K{$_shop_color} $_shop_name %k%f%b "
else
  _shop_label="\\[\\e[1;97;${_shop_ansi}m\\] $_shop_name \\[\\e[0m\\] "
fi

# An alias with the same name would break the function definitions below.
unalias kc version 2>/dev/null || true

# Prompt tools such as oh-my-posh and starship rebuild PS1 for every prompt, so the label is added each time.
_shop_prompt() {
  case "$PS1" in
    "$_shop_label"*) ;;
    *) PS1="$_shop_label$PS1" ;;
  esac
}

kc() { kubectl --context "kind-$CLUSTER" "$@"; }

# The step or commit that an image tag was built from.
_shop_source() {
  local step
  step="$(awk -v tag="$1" '{ sub(/\r$/, "") } index($2, tag) == 1 || index(tag, $2) == 1 { print $1 }' "$_shop_root/scripts/steps.txt")"
  if [ -n "$step" ]; then
    printf '%s\n' "$step"
  else
    git -C "$_shop_root" log -1 --format='commit %h, %s' "$1" 2>/dev/null || echo "unknown commit"
  fi
}

# Reads the pods, not the Deployment, so it shows what is running even in the middle of a rollout.
version() {
  local service images image
  printf '%s  %s  %s\n' "$_shop_name" "$CLUSTER" "$URL"
  for service in orders-api payments-api; do
    images="$(kc get pods -l "app=$service" -o jsonpath='{range .items[*]}{.spec.containers[0].image}{"\n"}{end}')" || return 1
    if [ -z "$images" ]; then
      printf '  %s: no pods\n' "$service"
      continue
    fi
    printf '%s\n' "$images" | sort -u | while read -r image; do
      printf '  %-22s %s\n' "$image" "$(_shop_source "${image##*:}")"
    done
  done
}

if [ -n "${ZSH_VERSION:-}" ]; then
  autoload -Uz add-zsh-hook
  add-zsh-hook precmd _shop_prompt
elif [[ "${PROMPT_COMMAND[*]:-}" != *_shop_prompt* ]]; then
  if [[ "$(declare -p PROMPT_COMMAND 2>/dev/null)" == "declare -a"* ]]; then
    PROMPT_COMMAND+=(_shop_prompt)
  else
    PROMPT_COMMAND="${PROMPT_COMMAND:+$PROMPT_COMMAND
}_shop_prompt"
  fi
fi
_shop_prompt
