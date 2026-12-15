#!/usr/bin/env bash
set -euo pipefail

: "${REGISTRY:?}" "${GITHUB_SHA:?}" "${IAC_REPOSITORY_URL:?}" "${IAC_IMAGE_VALUES:?}"
[[ "$GITHUB_SHA" =~ ^[a-f0-9]{40}$ ]]
if [[ "${ACT:-}" != true ]]; then
  : "${IAC_TOKEN:?}"
  authorization=$(printf 'x-access-token:%s' "$IAC_TOKEN" | base64 -w0)
  echo "::add-mask::$authorization"
  export GIT_CONFIG_COUNT=1
  export GIT_CONFIG_KEY_0=http.https://github.com/.extraheader
  export GIT_CONFIG_VALUE_0="AUTHORIZATION: basic $authorization"
fi
export GIT_TERMINAL_PROMPT=0

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
git clone --depth 1 --branch cd-dev "$IAC_REPOSITORY_URL" "$work/iac"
cd "$work/iac"
git ls-files --error-unmatch "$IAC_IMAGE_VALUES"
printf 'image:\n  repository: %s/workshop/quickapp-monolith\n  tag: "%s"\n' \
  "$REGISTRY" "$GITHUB_SHA" > "$IAC_IMAGE_VALUES"
if git diff --quiet -- "$IAC_IMAGE_VALUES"; then
  exit 0
fi
git add -- "$IAC_IMAGE_VALUES"
git -c user.name=quickapp-ci -c user.email=quickapp-ci@users.noreply.github.com \
  commit -m "Deploy QuickApp $GITHUB_SHA"
git push origin HEAD:refs/heads/cd-dev
