apk add --no-cache curl jq >/dev/null;
KC_PUB="$KC_PUBLIC_URL/realms/agileplanner";
KC_INT="$KC_INTERNAL_URL/realms/agileplanner";
gql() {
  curl -s -X POST "$WIKIJS_URL/graphql" -H "Content-Type: application/json" ${JWT:+-H "Authorization: Bearer $JWT"} --data "$1";
};
login_body() {
  jq -n --arg u "$ADMIN_EMAIL" --arg p "$ADMIN_PASSWORD" '{query:"mutation($u:String!,$p:String!){authentication{login(username:$u,password:$p,strategy:\"local\"){jwt responseResult{succeeded message}}}}",variables:{u:$u,p:$p}}';
};
JWT="";
i=0;
while [ $i -lt 100 ]; do
  i=$((i+1));
  JWT=$(gql "$(login_body)" | jq -r '.data.authentication.login.jwt // empty');
  [ -n "$JWT" ] && break;
  echo "waiting for wiki admin login ($i)...";
  sleep 3;
done;
[ -z "$JWT" ] && { echo "ERROR: admin login never succeeded; skipping OIDC setup."; exit 0; };
echo "got admin jwt; ensuring Contributors group...";
GID=$(gql '{"query":"{groups{list{id name}}}"}' | jq -r '.data.groups.list[] | select(.name=="Contributors") | .id' | head -n1);
if [ -z "$GID" ]; then
  gql '{"query":"mutation{groups{create(name:\"Contributors\"){responseResult{succeeded message}}}}"}' >/dev/null;
  GID=$(gql '{"query":"{groups{list{id name}}}"}' | jq -r '.data.groups.list[] | select(.name=="Contributors") | .id' | head -n1);
fi;
[ -z "$GID" ] && { echo "ERROR: could not ensure Contributors group"; exit 0; };
echo "Contributors group id: $GID; granting page permissions...";
group_body() {
  jq -n --argjson gid "$GID" '
    {query:"mutation($id:Int!,$n:String!,$r:String!,$p:[String]!,$pr:[PageRuleInput]!){groups{update(id:$id,name:$n,redirectOnLogin:$r,permissions:$p,pageRules:$pr){responseResult{succeeded message}}}}",
     variables:{id:$gid,n:"Contributors",r:"/",
       p:["read:pages","write:pages","manage:pages","delete:pages","read:comments","write:comments","read:assets","write:assets","read:source","read:history"],
       pr:[{id:"default",deny:false,match:"START",roles:["read:pages","write:pages","manage:pages","read:comments","write:comments","read:assets","read:source","read:history"],path:"",locales:[]}]}}';
};
GRES=$(gql "$(group_body)");
echo "group update: $(echo "$GRES" | jq -c '.data.groups.update.responseResult // .errors')";
echo "setting site host to $WIKI_PUBLIC_URL BEFORE the strategy update (passport bakes";
echo "the OAuth callback URL from the site host when strategies reload)...";
HRES=$(gql "$(jq -n --arg h "$WIKI_PUBLIC_URL" '{query:"mutation($h:String!){site{updateConfig(host:$h){responseResult{succeeded message}}}}",variables:{h:$h}}')");
echo "site host: $(echo "$HRES" | jq -c '.data.site.updateConfig.responseResult // .errors')";
echo "configuring Keycloak strategy...";
strat_body() {
  jq -n --arg cid "$OIDC_CLIENT_ID" --arg csec "$OIDC_CLIENT_SECRET" --arg pub "$KC_PUB" --arg int "$KC_INT" --arg wiki "$WIKI_PUBLIC_URL" --argjson gid "$GID" '
    def w(x): {v:x}|tojson;
    {query:"mutation($s:[AuthenticationStrategyInput]!){authentication{updateStrategies(strategies:$s){responseResult{succeeded errorCode message}}}}",
     variables:{s:[
       {key:"local",strategyKey:"local",displayName:"Local",order:0,isEnabled:true,selfRegistration:false,domainWhitelist:[],autoEnrollGroups:[],config:[]},
       {key:"3f52a2b4-de52-4d0a-a8c5-1442e2f0e2a2",strategyKey:"oidc",displayName:"Keycloak",order:1,isEnabled:true,selfRegistration:true,domainWhitelist:[],autoEnrollGroups:[$gid],config:[
         {key:"clientId",value:w($cid)},
         {key:"clientSecret",value:w($csec)},
         {key:"authorizationURL",value:w($pub+"/protocol/openid-connect/auth")},
         {key:"tokenURL",value:w($int+"/protocol/openid-connect/token")},
         {key:"userInfoURL",value:w($int+"/protocol/openid-connect/userinfo")},
         {key:"issuer",value:w($pub)},
         {key:"logoutURL",value:w($pub+"/protocol/openid-connect/logout?client_id="+$cid+"&post_logout_redirect_uri="+($wiki|@uri))},
         {key:"emailClaim",value:w("email")},
         {key:"displayNameClaim",value:w("preferred_username")},
         {key:"mapGroups",value:w(false)},
         {key:"groupsClaim",value:w("groups")},
         {key:"skipUserProfile",value:w(false)},
         {key:"acrValues",value:w("")}
       ]}
     ]}}';
};
SRES=$(gql "$(strat_body)");
echo "strategy update: $(echo "$SRES" | jq -c '.data.authentication.updateStrategies.responseResult // .errors')";
echo "verifying stored strategies...";
gql '{"query":"{authentication{activeStrategies{key displayName isEnabled selfRegistration autoEnrollGroups}}}"}' | jq -c '.data.authentication.activeStrategies // .errors';
echo "enrolling existing users into Contributors (fixes accounts created before groups were set)...";
for uid in $(gql '{"query":"{users{list{id email}}}"}' | jq -r '.data.users.list[] | select(.id > 2) | .id'); do
  R=$(gql "{\"query\":\"mutation{groups{assignUser(groupId:$GID,userId:$uid){responseResult{succeeded message}}}}\"}");
  echo "assign user $uid: $(echo "$R" | jq -c '.data.groups.assignUser.responseResult // .errors')";
done;
echo "Wiki.js OIDC setup done.";
